using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class WindowsUpdateService
{
    private static readonly HttpClient MetadataHttp = CreateHttpClient(TimeSpan.FromSeconds(25));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(TimeSpan.FromMinutes(8));

    private static string UpdatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VoltGuard",
        "Updates");

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VoltGuard-Windows/{VoltGuardReleaseInfo.CurrentVersion}");
        return client;
    }

    public void CleanupOldInstallers()
    {
        try
        {
            if (!Directory.Exists(UpdatesDirectory)) return;
            foreach (var pattern in new[] { "*.exe", "*.tmp" })
            {
                foreach (var file in Directory.EnumerateFiles(UpdatesDirectory, pattern))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch { }
    }

    public async Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        AppcastManifest? manifest = null;

        try
        {
            var json = await MetadataHttp.GetStringAsync(VoltGuardReleaseInfo.AppcastUrl, ct);
            manifest = AppcastManifest.Parse(json);
        }
        catch { }

        manifest ??= await TryFetchGitHubReleaseFallbackAsync(ct);

        if (manifest is null)
        {
            return new AppUpdateCheckResult(
                VoltGuardReleaseInfo.CurrentVersion,
                VoltGuardReleaseInfo.CurrentBuild,
                VoltGuardReleaseInfo.CurrentVersion,
                VoltGuardReleaseInfo.CurrentBuild,
                DateTime.UtcNow.ToString("yyyy-MM-dd"),
                false,
                null,
                null,
                [], [], [], [],
                DateTimeOffset.Now
            );
        }

        var isAvailable = manifest.IsNewerThan(VoltGuardReleaseInfo.CurrentVersion, VoltGuardReleaseInfo.CurrentBuild);
        return new AppUpdateCheckResult(
            CurrentVersion: VoltGuardReleaseInfo.CurrentVersion,
            CurrentBuild: VoltGuardReleaseInfo.CurrentBuild,
            LatestVersion: manifest.Version,
            LatestBuild: manifest.Build,
            PublishedAt: manifest.PublishedAt,
            IsUpdateAvailable: isAvailable,
            InstallerUrl: manifest.InstallerUrl,
            ExpectedSha256: manifest.Sha256,
            ChangesEn: manifest.ChangesEn,
            FixesEn: manifest.FixesEn,
            ChangesId: manifest.ChangesId,
            FixesId: manifest.FixesId,
            CheckedAt: DateTimeOffset.Now
        );
    }

    public async Task<(bool Success, string Message)> DownloadAndInstallUpdateAsync(
        AppUpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerUrl))
            return (false, "Missing installer download URL.");

        if (string.IsNullOrWhiteSpace(update.ExpectedSha256))
            return (false, "Missing SHA-256 digest in update manifest. Update aborted.");

        Directory.CreateDirectory(UpdatesDirectory);
        var installerPath = Path.Combine(UpdatesDirectory, $"VoltGuard-Windows-Setup-{update.LatestVersion}.exe");
        var tempPath = installerPath + ".tmp";

        try
        {
            using var response = await DownloadHttp.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct))
            await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;

                while (true)
                {
                    var read = await remoteStream.ReadAsync(buffer, ct);
                    if (read == 0) break;
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    totalRead += read;
                    if (totalBytes > 0)
                        progress?.Report(Math.Clamp((double)totalRead / totalBytes * 100.0, 0, 100));
                }

                await fileStream.FlushAsync(ct);
                fileStream.Position = 0;
                if (!AppcastManifest.VerifySha256Stream(fileStream, update.ExpectedSha256))
                {
                    TryDelete(tempPath);
                    return (false, "Installer SHA-256 verification failed. Update aborted.");
                }
            }

            File.Move(tempPath, installerPath, overwrite: true);
            progress?.Report(100);

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
                UseShellExecute = true
            });

            return (true, $"Launching VoltGuard v{update.LatestVersion} installer...");
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            return (false, $"Update failed: {ex.Message}");
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static async Task<AppcastManifest?> TryFetchGitHubReleaseFallbackAsync(CancellationToken ct)
    {
        try
        {
            var raw = await MetadataHttp.GetStringAsync(VoltGuardReleaseInfo.GitHubLatestReleaseApi, ct);
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? VoltGuardReleaseInfo.CurrentVersion;
            var publishedRaw = root.TryGetProperty("published_at", out var pubProp) ? pubProp.GetString() ?? "" : "";
            var published = publishedRaw.Length >= 10 ? publishedRaw[..10] : publishedRaw;

            var installerUrl = VoltGuardReleaseInfo.DefaultInstallerUrl;
            string? shaUrl = null;

            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    if (name.Equals("VoltGuard-Windows-Setup.exe", StringComparison.OrdinalIgnoreCase))
                        installerUrl = asset.GetProperty("browser_download_url").GetString() ?? installerUrl;
                    else if (name.Equals("VoltGuard-Windows-Setup.exe.sha256", StringComparison.OrdinalIgnoreCase))
                        shaUrl = asset.GetProperty("browser_download_url").GetString();
                }
            }

            string? sha256 = null;
            if (!string.IsNullOrWhiteSpace(shaUrl))
            {
                try { sha256 = (await MetadataHttp.GetStringAsync(shaUrl, ct)).Trim(); } catch { }
            }

            return new AppcastManifest(
                Version: tag,
                Build: "2",
                PublishedAt: published,
                InstallerUrl: installerUrl,
                Sha256: sha256,
                ChangesEn: ["Latest GitHub Release available"],
                FixesEn: [],
                ChangesId: ["Rilis GitHub terbaru tersedia"],
                FixesId: []
            );
        }
        catch
        {
            return null;
        }
    }
}
