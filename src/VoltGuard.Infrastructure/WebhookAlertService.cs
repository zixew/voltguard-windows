using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace VoltGuard.Infrastructure;

public sealed class WebhookAlertService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly Dictionary<string, DateTimeOffset> _lastSentByEvent = new(StringComparer.OrdinalIgnoreCase);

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

        if (!Uri.TryCreate(webhookUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return (false, "Webhook URL must start with http:// or https://.");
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
                return (false, $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");

            _lastSentByEvent[eventName] = now;
            return (true, $"Webhook delivered ({(int)response.StatusCode}).");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
