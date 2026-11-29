using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace VoltGuard.Infrastructure;

public sealed class WebhookAlertService
{
    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
        Timeout = TimeSpan.FromSeconds(5)
    };
    private readonly Dictionary<string, DateTimeOffset> _lastSentByEvent = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsSafeWebhookUri(string? raw, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var parsed)) return false;
        if (!string.IsNullOrEmpty(parsed.UserInfo)) return false;
        var host = parsed.Host.ToLowerInvariant();
        if (string.IsNullOrEmpty(host) || host == "169.254.169.254" || host == "metadata.google.internal")
            return false;

        if (parsed.Scheme == Uri.UriSchemeHttps)
        {
            uri = parsed;
            return true;
        }
        if (parsed.Scheme == Uri.UriSchemeHttp && IsLocalOrLanHost(host))
        {
            uri = parsed;
            return true;
        }
        return false;
    }

    public static bool IsLocalOrLanHost(string host)
    {
        if (host is "localhost" or "127.0.0.1" or "::1" || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!IPAddress.TryParse(host, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168);
    }

    public async Task<(bool Sent, string Message)> SendAsync(
        string? webhookUrl,
        string eventName,
        int percentage,
        int chargeLimit,
        double? temperatureCelsius,
        string oemModel,
        bool bypassCooldown = false)
    {
        if (string.IsNullOrWhiteSpace(webhookUrl))
            return (false, "Webhook URL is empty.");

        if (!IsSafeWebhookUri(webhookUrl, out var uri) || uri is null)
        {
            return (false, "Webhook URL must use HTTPS for public hosts (HTTP allowed only for LAN/.local).");
        }

        var now = DateTimeOffset.UtcNow;
        if (!bypassCooldown &&
            _lastSentByEvent.TryGetValue(eventName, out var last) &&
            (now - last) < TimeSpan.FromMinutes(10))
        {
            return (false, "Cooldown active.");
        }

        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                source = "VoltGuard.Windows",
                @event = eventName,
                percentage,
                chargeLimit,
                temperatureCelsius,
                oemModel,
                timestampUtc = now.ToString("O")
            });

            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(uri, content);
            if (!response.IsSuccessStatusCode)
                return (false, $"HTTP {(int)response.StatusCode}");

            _lastSentByEvent[eventName] = now;
            return (true, $"Webhook delivered ({(int)response.StatusCode}).");
        }
        catch
        {
            return (false, "Webhook request failed.");
        }
    }
}
