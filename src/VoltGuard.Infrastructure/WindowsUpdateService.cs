using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class WindowsUpdateService
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static string UpdatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VoltGuard",
        "Updates");

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VoltGuard-Windows/{VoltGuardReleaseInfo.CurrentVersion}");
        return client;
    }

    public void CleanupOldInstallers()
    {
        try
        {
            if (!Directory.Exists(UpdatesDirectory)) return;
            foreach (var file in Directory.EnumerateFiles(UpdatesDirectory, "*.exe"))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    public async Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        AppcastManifest? manifest = null;

        try
        {
            var json = await Http.GetStringAsync(VoltGuardReleaseInfo.AppcastUrl, ct);
            manifest = AppcastManifest.Parse(json);
        }
        catch { }

        if (manifest is null)
            manifest = await TryFetchGitHubReleaseFallbackAsync(ct);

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

        Directory.CreateDirectory(UpdatesDirectory);
        var installerPath = Path.Combine(UpdatesDirectory, $"VoltGuard-Windows-Setup-{update.LatestVersion}.exe");

        try
        {
            using var response = await Http.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            await using var ms = new MemoryStream();
            var buffer = new byte[81920];
            long totalRead = 0;

            while (true)
            {
                var read = await stream.ReadAsync(buffer, ct);
                if (read == 0) break;
                await ms.WriteAsync(buffer.AsMemory(0, read), ct);
                totalRead += read;
                if (totalBytes > 0)
                    progress?.Report(Math.Clamp((double)totalRead / totalBytes * 100.0, 0, 100));
            }

            var bytes = ms.ToArray();
            if (!AppcastManifest.VerifySha256(bytes, update.ExpectedSha256))
                return (false, "Installer SHA-256 verification failed. Update aborted.");

            await File.WriteAllBytesAsync(installerPath, bytes, ct);
            progress?.Report(100);

            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
                UseShellExecute = true
            });

            return (true, $"Launching VoltGuard v{update.LatestVersion} installer...");
        }
        catch (Exception ex)
        {
            return (false, $"Update failed: {ex.Message}");
        }
    }

    private static async Task<AppcastManifest?> TryFetchGitHubReleaseFallbackAsync(CancellationToken ct)
    {
        try
        {
            var raw = await Http.GetStringAsync(VoltGuardReleaseInfo.GitHubLatestReleaseApi, ct);
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? VoltGuardReleaseInfo.CurrentVersion;
            var published = root.TryGetProperty("published_at", out var pubProp)
                ? pubProp.GetString()?[..10] ?? ""
                : "";

            var installerUrl = VoltGuardReleaseInfo.DefaultInstallerUrl;
            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        installerUrl = asset.GetProperty("browser_download_url").GetString() ?? installerUrl;
                        break;
                    }
                }
            }

            return new AppcastManifest(
                Version: tag,
                Build: "1",
                PublishedAt: published,
                InstallerUrl: installerUrl,
                Sha256: null,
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
