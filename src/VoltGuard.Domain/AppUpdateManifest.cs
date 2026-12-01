using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace VoltGuard.Domain;

public static class VoltGuardReleaseInfo
{
    public const string CurrentVersion = "2.5.0";
    public const string CurrentBuild = "23";
    public const string WebsiteUrl = "https://voltguard-mocha.vercel.app";
    public const string AppcastUrl = "https://voltguard-mocha.vercel.app/appcast-windows.json";
    public const string GitHubLatestReleaseApi = "https://api.github.com/repos/zixew/voltguard-windows/releases/latest";
    public const string DefaultInstallerUrl = "https://github.com/zixew/voltguard-windows/releases/latest/download/VoltGuard-Windows-Setup.exe";
    public const string DefaultBinaryUrl = "https://github.com/zixew/voltguard-windows/releases/latest/download/VoltGuard.exe";
}

public sealed record AppcastManifest(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("build")] string Build,
    [property: JsonPropertyName("publishedAt")] string PublishedAt,
    [property: JsonPropertyName("installerURL")] string InstallerUrl,
    [property: JsonPropertyName("sha256")] string? Sha256,
    [property: JsonPropertyName("binaryURL")] string? BinaryUrl,
    [property: JsonPropertyName("binarySha256")] string? BinarySha256,
    [property: JsonPropertyName("changesEN")] string[] ChangesEn,
    [property: JsonPropertyName("fixesEN")] string[] FixesEn,
    [property: JsonPropertyName("changesID")] string[] ChangesId,
    [property: JsonPropertyName("fixesID")] string[] FixesId
)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Regex SafeSemVerRegex = new(@"^\d+\.\d+\.\d+$", RegexOptions.Compiled);
    private static readonly HashSet<string> AllowedUpdateHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "voltguard-mocha.vercel.app",
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    public static bool IsSafeSemVer(string? version) =>
        !string.IsNullOrWhiteSpace(version) && SafeSemVerRegex.IsMatch(version.Trim().TrimStart('v', 'V'));

    public static bool IsAllowedUpdateUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && AllowedUpdateHosts.Contains(uri.Host);

    public static AppcastManifest? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var manifest = JsonSerializer.Deserialize<AppcastManifest>(json, JsonOptions);
            if (manifest is null
                || !IsSafeSemVer(manifest.Version)
                || !IsAllowedUpdateUrl(manifest.InstallerUrl))
                return null;
            return manifest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public bool IsNewerThan(string currentVersion, string currentBuild)
    {
        var remoteVer = ParseVersionSafe(Version);
        var localVer = ParseVersionSafe(currentVersion);
        var cmp = remoteVer.CompareTo(localVer);
        if (cmp != 0) return cmp > 0;

        if (int.TryParse(Build, out var remoteBuild) && int.TryParse(currentBuild, out var localBuild))
            return remoteBuild > localBuild;

        return false;
    }

    public static bool VerifySha256(byte[] fileBytes, string? expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex)) return false;
        var actual = Convert.ToHexString(SHA256.HashData(fileBytes));
        return string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static bool VerifySha256Stream(Stream stream, string? expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex)) return false;
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static Version ParseVersionSafe(string raw)
    {
        var clean = raw.TrimStart('v', 'V').Split('-')[0];
        return System.Version.TryParse(clean, out var parsed) ? parsed : new Version(0, 0, 0);
    }
}

public sealed record AppUpdateCheckResult(
    string CurrentVersion,
    string CurrentBuild,
    string LatestVersion,
    string LatestBuild,
    string PublishedAt,
    bool IsUpdateAvailable,
    string? InstallerUrl,
    string? ExpectedSha256,
    string? BinaryUrl,
    string? BinarySha256,
    string[] ChangesEn,
    string[] FixesEn,
    string[] ChangesId,
    string[] FixesId,
    DateTimeOffset CheckedAt
);
