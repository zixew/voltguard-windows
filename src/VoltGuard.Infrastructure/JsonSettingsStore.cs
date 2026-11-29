using System.IO;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class JsonSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VoltGuard",
        "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return AppSettings.Default;
            var json = File.ReadAllText(SettingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            return loaded is null ? AppSettings.Default : Sanitize(loaded);
        }
        catch
        {
            return AppSettings.Default;
        }
    }

    public static AppSettings Sanitize(AppSettings s)
    {
        var radius = s.CornerRadius is >= 6.0 and <= 20.0 ? s.CornerRadius : 12.0;
        var accent = !string.IsNullOrWhiteSpace(s.AccentHex) && s.AccentHex.Trim().TrimStart('#').Length == 6
            ? s.AccentHex
            : "#10B981";
        var limit = Math.Clamp(s.ChargeLimitPercent == 0 ? 80 : s.ChargeLimitPercent, 50, 100);
        var hyst = Math.Clamp(s.SailingHysteresisPercent == 0 ? 5 : s.SailingHysteresisPercent, 2, 15);
        var maxTemp = s.MaxTemperatureCelsius is >= 35.0 and <= 55.0 ? s.MaxTemperatureCelsius : 43.0;

        var cleanWebhook = string.IsNullOrWhiteSpace(s.WebhookUrl) ? null : s.WebhookUrl.Trim();
        var cleanChargeOnWebhook = string.IsNullOrWhiteSpace(s.ChargeOnWebhookUrl) ? null : s.ChargeOnWebhookUrl.Trim();

        var scrim = s.WallpaperScrimOpacity is >= 0.2 and <= 0.95 ? s.WallpaperScrimOpacity : 0.70;
        var surfaceOp = s.SurfaceOpacity is >= 0.5 and <= 1.0 ? s.SurfaceOpacity : 0.94;

        return s with
        {
            CornerRadius = radius,
            AccentHex = accent,
            ChargeLimitPercent = limit,
            SailingHysteresisPercent = hyst,
            MaxTemperatureCelsius = maxTemp,
            Schedules = s.Schedules ?? AppSettings.Default.Schedules,
            WebhookUrl = cleanWebhook,
            ChargeOnWebhookUrl = cleanChargeOnWebhook,
            ProcessProfiles = s.ProcessProfiles ?? AppSettings.Default.ProcessProfiles,
            WallpaperScrimOpacity = scrim,
            SurfaceOpacity = surfaceOp
        };
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            var tempPath = SettingsPath + ".tmp";
            var json = JsonSerializer.Serialize(Sanitize(settings), JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        catch { }
    }
}
