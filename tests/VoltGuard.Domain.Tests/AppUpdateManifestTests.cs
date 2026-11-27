using System.Security.Cryptography;
using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class AppUpdateManifestTests
{
    [Fact]
    public void Parse_And_CompareVersionAndBuild_WorksCorrectly()
    {
        const string json = """
        {
          "version": "1.2.0",
          "build": "3",
          "publishedAt": "2026-12-01",
          "installerURL": "https://github.com/zixew/voltguard-windows/releases/latest/download/VoltGuard-Windows-Setup.exe",
          "sha256": "abc123",
          "changesEN": ["New feature"],
          "fixesEN": ["Bug fix"],
          "changesID": ["Fitur baru"],
          "fixesID": ["Perbaikan bug"]
        }
        """;

        var manifest = AppcastManifest.Parse(json);
        Assert.NotNull(manifest);
        Assert.True(manifest!.IsNewerThan("1.1.0", "2"));
        Assert.True(manifest.IsNewerThan("1.2.0", "2"));
        Assert.False(manifest.IsNewerThan("1.2.0", "3"));
        Assert.False(manifest.IsNewerThan("1.3.0", "1"));
    }

    [Fact]
    public void VerifySha256_MatchesExpectedDigestAndFailsClosedWhenMissing()
    {
        var payload = "VoltGuardWindowsPayload"u8.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(payload));

        Assert.True(AppcastManifest.VerifySha256(payload, digest));
        Assert.False(AppcastManifest.VerifySha256(payload, "000000"));
        Assert.False(AppcastManifest.VerifySha256(payload, null));
        Assert.False(AppcastManifest.VerifySha256(payload, ""));
    }
}
