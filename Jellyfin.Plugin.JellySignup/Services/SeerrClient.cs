using System.Net.Http.Json;
using System.Text.Json;
using Jellyfin.Plugin.JellySignup.Model;

namespace Jellyfin.Plugin.JellySignup.Services;

public sealed record SeerrUser(int Id, string JellyfinId, string Email);

public sealed class SeerrClient
{
    /// <summary>E-Mail-Typen: genehmigt (4), verfügbar (8), abgelehnt (64).</summary>
    private const int EmailTypes = 76;

    /// <summary>Anfragen, automatisch genehmigen, 4K und erweiterte Optionen. Nie Admin- oder Verwaltungsrechte.</summary>
    public const int AllowedPermissions = 32 | 128 | 1024 | 8192;

    private readonly IHttpClientFactory _http;
    private readonly SecretStore _secrets;

    public SeerrClient(IHttpClientFactory http, SecretStore secrets)
    {
        _http = http;
        _secrets = secrets;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Plugin.Instance?.Configuration.SeerrUrl) && !string.IsNullOrWhiteSpace(_secrets.Get().SeerrApiKey);

    /// <summary>Übernimmt die SMTP-Daten aus Seerr in die Plugin-Einstellungen.</summary>
    public async Task ImportSmtpAsync(CancellationToken ct)
    {
        var plugin = Plugin.Instance!;
        var cfg = plugin.Configuration;
        var root = await SendAsync(HttpMethod.Get, "/api/v1/settings/notifications/email", null, ct).ConfigureAwait(false);
        var o = root.GetProperty("options");

        bool Flag(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

        if (string.IsNullOrWhiteSpace(Text(o, "smtpHost")) || string.IsNullOrWhiteSpace(Text(o, "emailFrom")))
        {
            throw new InvalidOperationException("In Seerr ist noch kein SMTP-Server eingetragen.");
        }

        cfg.SmtpHost = Text(o, "smtpHost");
        cfg.SmtpFrom = Text(o, "emailFrom");
        cfg.SmtpUser = Text(o, "authUser");
        if (!string.IsNullOrWhiteSpace(Text(o, "senderName")))
        {
            cfg.SmtpSenderName = Text(o, "senderName");
        }

        if (o.TryGetProperty("smtpPort", out var port) && port.TryGetInt32(out var p))
        {
            cfg.SmtpPort = p;
        }

        cfg.SmtpSecurity = Flag("secure") ? "ssl" : Flag("ignoreTls") ? "none" : "starttls";
        plugin.SaveConfiguration();
        var password = Text(o, "authPass");
        _secrets.Update(s => s.SmtpPassword = password);
    }

    /// <summary>Legt den Nutzer in Seerr an und richtet E-Mail, Benachrichtigungen und Rechte ein. Mehrfach ausführbar.</summary>
    public async Task SetupUserAsync(Guid jellyfinId, string email, Profile? profile, CancellationToken ct)
    {
        var id = jellyfinId.ToString("N");
        await SendAsync(HttpMethod.Post, "/api/v1/user/import-from-jellyfin", new { jellyfinUserIds = new[] { id } }, ct).ConfigureAwait(false);
        var user = (await GetUsersAsync(ct).ConfigureAwait(false)).FirstOrDefault(u => u.JellyfinId == id)
            ?? throw new InvalidOperationException("Seerr hat den Nutzer nicht übernommen.");

        var main = new Dictionary<string, object> { ["email"] = email, ["locale"] = "de" };
        if (profile is { MovieQuotaLimit: > 0 })
        {
            main["movieQuotaLimit"] = profile.MovieQuotaLimit;
            main["movieQuotaDays"] = Math.Max(1, profile.MovieQuotaDays);
        }

        if (profile is { TvQuotaLimit: > 0 })
        {
            main["tvQuotaLimit"] = profile.TvQuotaLimit;
            main["tvQuotaDays"] = Math.Max(1, profile.TvQuotaDays);
        }

        var basePath = "/api/v1/user/" + user.Id + "/settings/";
        await SendAsync(HttpMethod.Post, basePath + "main", main, ct).ConfigureAwait(false);
        await SendAsync(HttpMethod.Post, basePath + "notifications", new { notificationTypes = new { email = EmailTypes } }, ct).ConfigureAwait(false);
        if (profile is { SeerrCustom: true })
        {
            await SendAsync(HttpMethod.Post, basePath + "permissions", new { permissions = profile.SeerrPermissions & AllowedPermissions }, ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<SeerrUser>> GetUsersAsync(CancellationToken ct)
    {
        const int Take = 100;
        var list = new List<SeerrUser>();
        for (var skip = 0; skip < 10000; skip += Take)
        {
            var root = await SendAsync(HttpMethod.Get, "/api/v1/user?take=" + Take + "&skip=" + skip, null, ct).ConfigureAwait(false);
            var results = root.GetProperty("results");
            foreach (var u in results.EnumerateArray())
            {
                list.Add(new SeerrUser(
                    u.GetProperty("id").GetInt32(),
                    Text(u, "jellyfinUserId").Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant(),
                    Text(u, "email")));
            }

            if (results.GetArrayLength() < Take)
            {
                break;
            }
        }

        return list;
    }

    private static string Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var url = Plugin.Instance!.Configuration.SeerrUrl;
        var key = _secrets.Get().SeerrApiKey;
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Zuerst Seerr-Adresse und API-Schlüssel speichern.");
        }

        using var request = new HttpRequestMessage(method, url + path);
        request.Headers.Add("X-Api-Key", key);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var detail = text.Length > 160 ? text[..160] : text;
            throw new InvalidOperationException("Seerr " + (int)response.StatusCode + " bei " + path.Split('?')[0] + ": " + detail);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }
}
