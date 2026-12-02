using System.Text.Json;
using System.Text.Json.Serialization;
using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class CustomProfileAndDischargeTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: true) }
    };

    [Fact]
    public void CustomChargeProfile_PersistsAndRoundTripsThroughJson()
    {
        var custom = new CustomChargeProfile(
            ChargeLimitPercent: 72,
            IsLimitEnabled: true,
            IsSailingEnabled: true,
            SailingHysteresisPercent: 7,
            IsThermalGuardEnabled: true,
            MaxTemperatureCelsius: 41.5);

        var settings = AppSettings.Default with { CustomProfile = custom };
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

        Assert.NotNull(loaded);
        Assert.NotNull(loaded!.CustomProfile);
        Assert.Equal(72, loaded.CustomProfile!.ChargeLimitPercent);
        Assert.True(loaded.CustomProfile.IsLimitEnabled);
        Assert.True(loaded.CustomProfile.IsSailingEnabled);
        Assert.Equal(7, loaded.CustomProfile.SailingHysteresisPercent);
        Assert.True(loaded.CustomProfile.IsThermalGuardEnabled);
        Assert.Equal(41.5, loaded.CustomProfile.MaxTemperatureCelsius);
    }

    [Fact]
    public void DischargeSettings_PersistAndRoundTripThroughJson()
    {
        var settings = AppSettings.Default with
        {
            ManualDischarge = true,
            AutoDischarge = true,
            ClamshellDischarge = true
        };

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

        Assert.NotNull(loaded);
        Assert.True(loaded!.ManualDischarge);
        Assert.True(loaded.AutoDischarge);
        Assert.True(loaded.ClamshellDischarge);
    }

    [Fact]
    public void LegacyJsonWithoutCustomProfileOrDischarge_DefaultsSafely()
    {
        const string legacyJson = """
            {
              "ChargeLimitPercent": 80,
              "Theme": "ObsidianSlate"
            }
            """;

        var loaded = JsonSerializer.Deserialize<AppSettings>(legacyJson, JsonOptions);

        Assert.NotNull(loaded);
        Assert.Null(loaded!.CustomProfile);
        Assert.False(loaded.ManualDischarge);
        Assert.False(loaded.AutoDischarge);
        Assert.False(loaded.ClamshellDischarge);
    }
}
