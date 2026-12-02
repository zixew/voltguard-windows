using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public enum UpdatePhase
{
    Idle,
    Downloading,
    Verifying,
    Installing,
    Completed
}

public sealed record UpdateProgressReport(UpdatePhase Phase, double Percent, string Detail);

public sealed class WindowsUpdateService
{
    private static readonly HttpClient MetadataHttp = CreateHttpClient(TimeSpan.FromSeconds(25));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(TimeSpan.FromMinutes(8));
    private const int MaxUpdateRedirects = 5;

    private static bool IsRedirectStatus(System.Net.HttpStatusCode code) =>
        code is System.Net.HttpStatusCode.MovedPermanently
            or System.Net.HttpStatusCode.Found
            or System.Net.HttpStatusCode.SeeOther
            or System.Net.HttpStatusCode.TemporaryRedirect
            or System.Net.HttpStatusCode.PermanentRedirect;

    internal static async Task<HttpResponseMessage> GetWithValidatedRedirectsAsync(
        HttpClient client,
        string initialUrl,
        HttpCompletionOption completionOption,
        CancellationToken ct)
    {
        var currentUrl = initialUrl;
        for (var hop = 0; hop <= MaxUpdateRedirects; hop++)
        {
            if (!AppcastManifest.IsAllowedUpdateUrl(currentUrl))
                throw new InvalidOperationException("Update URL host is not in the trusted allowlist.");

            var response = await client.GetAsync(currentUrl, completionOption, ct);
            if (!IsRedirectStatus(response.StatusCode))
                return response;

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
                throw new InvalidOperationException("Update server returned a redirect without Location header.");

            var nextUri = location.IsAbsoluteUri ? location : new Uri(new Uri(currentUrl), location);
            currentUrl = nextUri.ToString();
        }
        throw new InvalidOperationException("Too many redirects while downloading update.");
    }

    private static string UpdatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VoltGuard",
        "Updates");

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VoltGuard-Windows/{VoltGuardReleaseInfo.CurrentVersion}");
        return client;
    }

    public void CleanupOldInstallers()
    {
        try
        {
            if (!Directory.Exists(UpdatesDirectory)) return;
            var dirInfo = new DirectoryInfo(UpdatesDirectory);
            if ((dirInfo.Attributes & FileAttributes.ReparsePoint) != 0) return;
            foreach (var pattern in new[] { "*.exe", "*.tmp", "*.cmd" })
            {
                foreach (var file in Directory.EnumerateFiles(UpdatesDirectory, pattern))
                {
                    try
                    {
                        var attrs = File.GetAttributes(file);
                        if ((attrs & FileAttributes.ReparsePoint) == 0)
                            File.Delete(file);
                    }
                    catch { }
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
                null, null, null, null,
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
            BinaryUrl: manifest.BinaryUrl,
            BinarySha256: manifest.BinarySha256,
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
        CancellationToken ct = default,
        IProgress<UpdateProgressReport>? stageProgress = null)
    {
        if (!AppcastManifest.IsSafeSemVer(update.LatestVersion)
            || !AppcastManifest.IsAllowedUpdateUrl(update.InstallerUrl)
            || string.IsNullOrWhiteSpace(update.ExpectedSha256))
            return (false, "Missing or untrusted verified update package in manifest.");

        var cleanVersion = update.LatestVersion.Trim().TrimStart('v', 'V');
        var stagedDir = Path.Combine(UpdatesDirectory, Path.GetRandomFileName());
        Directory.CreateDirectory(stagedDir);
        var installerPath = Path.Combine(stagedDir, $"VoltGuard-Windows-Setup-{cleanVersion}.exe");
        var tempPath = installerPath + ".tmp";

        try
        {
            var verified = await DownloadAndVerifyAsync(update.InstallerUrl!, update.ExpectedSha256, tempPath, progress, ct, stageProgress);
            if (!verified)
                return (false, "Installer SHA-256 verification failed. Update aborted.");

            stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Installing, 35, "Staging verified installer..."));
            File.Move(tempPath, installerPath, overwrite: true);

            await using (var reverifyStream = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (!AppcastManifest.VerifySha256Stream(reverifyStream, update.ExpectedSha256))
                {
                    TryDelete(installerPath);
                    return (false, "Installer integrity re-check failed before launch.");
                }
            }

            progress?.Report(100);
            stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Installing, 75, $"Launching v{cleanVersion} installer..."));

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
                UseShellExecute = true
            });

            stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Completed, 100, $"Applying VoltGuard v{cleanVersion}..."));
            return (true, $"Applying VoltGuard v{cleanVersion}...");
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            return (false, $"Update failed: {ex.Message}");
        }
    }

    private static async Task<bool> DownloadAndVerifyAsync(
        string url,
        string expectedSha256,
        string destinationTempPath,
        IProgress<double>? progress,
        CancellationToken ct,
        IProgress<UpdateProgressReport>? stageProgress = null)
    {
        stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Downloading, 1, "Connecting to release server..."));
        using var response = await GetWithValidatedRedirectsAsync(DownloadHttp, url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? -1L;
        await using var remoteStream = await response.Content.ReadAsStreamAsync(ct);
        await using var fileStream = new FileStream(destinationTempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long totalRead = 0;

        while (true)
        {
            var read = await remoteStream.ReadAsync(buffer, ct);
            if (read == 0) break;
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            totalRead += read;
            if (totalBytes > 0)
            {
                var pct = Math.Clamp((double)totalRead / totalBytes * 100.0, 0, 100);
                progress?.Report(pct);
                var mbRead = totalRead / (1024.0 * 1024.0);
                var mbTotal = totalBytes / (1024.0 * 1024.0);
                stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Downloading, pct, $"Downloading ({mbRead:F1} / {mbTotal:F1} MB)..."));
            }
        }

        stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Downloading, 100, "Download complete."));
        stageProgress?.Report(new UpdateProgressReport(UpdatePhase.Verifying, 15, "Verifying SHA-256 signature..."));
        await fileStream.FlushAsync(ct);
        fileStream.Position = 0;
        if (!AppcastManifest.VerifySha256Stream(fileStream, expectedSha256))
        {
            fileStream.Close();
            TryDelete(destinationTempPath);
            return false;
        }
        return true;
    }

    private static bool IsDirectoryWritable(string? dirPath)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return false;
        try
        {
            var probe = Path.Combine(dirPath, $".vg-write-probe-{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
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
            var binaryUrl = VoltGuardReleaseInfo.DefaultBinaryUrl;
            string? shaUrl = null;
            string? binShaUrl = null;

            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    var dl = asset.GetProperty("browser_download_url").GetString();
                    if (name.Equals("VoltGuard-Windows-Setup.exe", StringComparison.OrdinalIgnoreCase))
                        installerUrl = dl ?? installerUrl;
                    else if (name.Equals("VoltGuard-Windows-Setup.exe.sha256", StringComparison.OrdinalIgnoreCase))
                        shaUrl = dl;
                    else if (name.Equals("VoltGuard.exe", StringComparison.OrdinalIgnoreCase))
                        binaryUrl = dl ?? binaryUrl;
                    else if (name.Equals("VoltGuard.exe.sha256", StringComparison.OrdinalIgnoreCase))
                        binShaUrl = dl;
                }
            }

            var sha256 = await FetchTrimmedAsync(shaUrl, ct);
            var binSha256 = await FetchTrimmedAsync(binShaUrl, ct);

            return new AppcastManifest(
                Version: tag,
                Build: VoltGuardReleaseInfo.CurrentBuild,
                PublishedAt: published,
                InstallerUrl: installerUrl,
                Sha256: sha256,
                BinaryUrl: binaryUrl,
                BinarySha256: binSha256,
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

    private static async Task<string?> FetchTrimmedAsync(string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            using var response = await GetWithValidatedRedirectsAsync(MetadataHttp, url, HttpCompletionOption.ResponseContentRead, ct);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadAsStringAsync(ct)).Trim();
        }
        catch { return null; }
    }
}
