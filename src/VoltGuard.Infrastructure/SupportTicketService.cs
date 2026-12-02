using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed record SupportAttachmentPayload(string Name, string MimeType, string DataBase64);

public sealed record SupportTicketRequest(
    string Category,
    string Title,
    string Description,
    string? ContactEmail,
    string Diagnostics,
    IReadOnlyList<string> AttachmentPaths);

public sealed record SupportTicketResult(
    bool Success,
    string? TicketId = null,
    string? ErrorMessage = null,
    int? StatusCode = null);

public sealed class SupportTicketService
{
    public const int MaxAttachments = 3;
    public const long MaxAttachmentBytes = 5 * 1024 * 1024; // 5 MB per attachment
    public const string SupportEndpoint = "https://voltguard-mocha.vercel.app/api/support";

    private readonly Func<HttpClient> _httpClientFactory;

    public SupportTicketService(Func<HttpClient>? httpClientFactory = null)
    {
        _httpClientFactory = httpClientFactory ?? CreateDefaultHttpClient;
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VoltGuard-Windows/{VoltGuardReleaseInfo.CurrentVersion}");
        return client;
    }

    public static string? ValidateRequest(SupportTicketRequest request)
    {
        if (request is null)
            return "Request cannot be null.";
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description))
            return "Please enter both a summary and detailed description.";
        if (request.Title.Trim().Length > 200)
            return "Summary must be 200 characters or fewer.";
        if (request.Description.Trim().Length > 8000)
            return "Description must be 8000 characters or fewer.";
        if (!string.IsNullOrWhiteSpace(request.ContactEmail) && !request.ContactEmail.Contains('@'))
            return "Contact email address is invalid.";
        if (request.AttachmentPaths.Count > MaxAttachments)
            return $"A maximum of {MaxAttachments} attachments is allowed.";
        return null;
    }

    public static async Task<IReadOnlyList<SupportAttachmentPayload>> EncodeAttachmentsAsync(
        IEnumerable<string> paths,
        CancellationToken ct = default)
    {
        var result = new List<SupportAttachmentPayload>();
        foreach (var path in paths.Take(MaxAttachments))
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                continue;

            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                continue;

            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxAttachmentBytes)
                continue;

            var ext = Path.GetExtension(path).ToLowerInvariant();
            var mime = ext is ".mp4" or ".mov" ? "video/mp4" : "image/png";
            var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            result.Add(new SupportAttachmentPayload(
                Path.GetFileName(path),
                mime,
                Convert.ToBase64String(bytes)));
        }
        return result;
    }

    public static string SerializePayload(
        SupportTicketRequest request,
        IReadOnlyList<SupportAttachmentPayload> attachments)
    {
        return JsonSerializer.Serialize(new
        {
            platform = "Windows",
            category = request.Category,
            appVersion = $"v{VoltGuardReleaseInfo.CurrentVersion} ({VoltGuardReleaseInfo.CurrentBuild})",
            deviceModel = Environment.MachineName,
            contactEmail = string.IsNullOrWhiteSpace(request.ContactEmail) ? null : request.ContactEmail.Trim(),
            title = request.Title.Trim(),
            description = request.Description.Trim(),
            diagnostics = request.Diagnostics,
            attachments = attachments.Select(a => new
            {
                name = a.Name,
                mimeType = a.MimeType,
                dataBase64 = a.DataBase64
            }).ToArray()
        });
    }

    public async Task<SupportTicketResult> SubmitAsync(SupportTicketRequest request, CancellationToken ct = default)
    {
        var validationError = ValidateRequest(request);
        if (validationError is not null)
            return new SupportTicketResult(false, ErrorMessage: validationError);

        try
        {
            var attachments = await EncodeAttachmentsAsync(request.AttachmentPaths, ct).ConfigureAwait(false);
            var payload = SerializePayload(request, attachments);

            using var http = _httpClientFactory();
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var resp = await http.PostAsync(SupportEndpoint, content, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (resp.IsSuccessStatusCode)
            {
                string? ticketId = "Submitted";
                try
                {
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("ticketId", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                        ticketId = idEl.GetString() ?? "Submitted";
                }
                catch { }
                return new SupportTicketResult(true, TicketId: ticketId, StatusCode: (int)resp.StatusCode);
            }

            return new SupportTicketResult(
                false,
                ErrorMessage: $"Submit failed (HTTP {(int)resp.StatusCode}).",
                StatusCode: (int)resp.StatusCode);
        }
        catch (Exception ex)
        {
            return new SupportTicketResult(false, ErrorMessage: ex.Message);
        }
    }
}
