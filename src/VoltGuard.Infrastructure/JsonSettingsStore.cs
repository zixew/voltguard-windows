using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class JsonSettingsStore
{
    private const string DpapiPrefix = "dpapi:";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: true) }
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
            if (loaded is null) return AppSettings.Default;
            var decrypted = loaded with
            {
                WebhookUrl = UnprotectSecret(loaded.WebhookUrl),
                ChargeOnWebhookUrl = UnprotectSecret(loaded.ChargeOnWebhookUrl)
            };
            return Sanitize(decrypted);
        }
        catch
        {
            return AppSettings.Default;
        }
    }

    public static string? ProtectSecret(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.StartsWith(DpapiPrefix, StringComparison.Ordinal)) return trimmed;
        if (!OperatingSystem.IsWindows()) return trimmed;
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(trimmed), null, DataProtectionScope.CurrentUser);
        return DpapiPrefix + Convert.ToBase64String(bytes);
    }

    public static string? UnprotectSecret(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (!trimmed.StartsWith(DpapiPrefix, StringComparison.Ordinal)) return trimmed;
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var raw = Convert.FromBase64String(trimmed[DpapiPrefix.Length..]);
            var plain = ProtectedData.Unprotect(raw, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return null;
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

        var cleanWebhook = WebhookAlertService.IsSafeWebhookUri(s.WebhookUrl, out var w1) ? w1!.AbsoluteUri : null;
        var cleanChargeOnWebhook = WebhookAlertService.IsSafeWebhookUri(s.ChargeOnWebhookUrl, out var w2) ? w2!.AbsoluteUri : null;
        var cleanWallpaper = !string.IsNullOrWhiteSpace(s.CustomWallpaperPath)
            && !s.CustomWallpaperPath.Contains("..")
            && !s.CustomWallpaperPath.StartsWith(@"\\", StringComparison.Ordinal)
            ? s.CustomWallpaperPath.Trim()
            : null;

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
            CustomWallpaperPath = cleanWallpaper,
            UseCustomWallpaper = cleanWallpaper is not null && s.UseCustomWallpaper,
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
            var sanitized = Sanitize(settings);
            var toPersist = sanitized with
            {
                WebhookUrl = ProtectSecret(sanitized.WebhookUrl),
                ChargeOnWebhookUrl = ProtectSecret(sanitized.ChargeOnWebhookUrl)
            };
            var json = JsonSerializer.Serialize(toPersist, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        catch { }
    }
}
