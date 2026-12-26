using System.Text.Json;

namespace Jellyfin.Plugin.JellySignup.Services;

public sealed class SeerrClient
{
    private readonly IHttpClientFactory _http;
    private readonly SecretStore _secrets;

    public SeerrClient(IHttpClientFactory http, SecretStore secrets)
    {
        _http = http;
        _secrets = secrets;
    }

    /// <summary>Übernimmt die SMTP-Daten aus Seerr in die Plugin-Einstellungen.</summary>
    public async Task ImportSmtpAsync(CancellationToken ct)
    {
        var plugin = Plugin.Instance!;
        var cfg = plugin.Configuration;
        var key = _secrets.Get().SeerrApiKey;
        if (string.IsNullOrWhiteSpace(cfg.SeerrUrl) || string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Zuerst Seerr-Adresse und API-Schlüssel speichern.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, cfg.SeerrUrl + "/api/v1/settings/notifications/email");
        request.Headers.Add("X-Api-Key", key);
        using var client = _http.CreateClient();
        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        var o = doc.RootElement.GetProperty("options");

        string Text(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        bool Flag(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

        if (string.IsNullOrWhiteSpace(Text("smtpHost")) || string.IsNullOrWhiteSpace(Text("emailFrom")))
        {
            throw new InvalidOperationException("In Seerr ist noch kein SMTP-Server eingetragen.");
        }

        cfg.SmtpHost = Text("smtpHost");
        cfg.SmtpFrom = Text("emailFrom");
        cfg.SmtpUser = Text("authUser");
        if (!string.IsNullOrWhiteSpace(Text("senderName")))
        {
            cfg.SmtpSenderName = Text("senderName");
        }

        if (o.TryGetProperty("smtpPort", out var port) && port.TryGetInt32(out var p))
        {
            cfg.SmtpPort = p;
        }

        cfg.SmtpSecurity = Flag("secure") ? "ssl" : Flag("ignoreTls") ? "none" : "starttls";
        plugin.SaveConfiguration();
        var password = Text("authPass");
        _secrets.Update(s => s.SmtpPassword = password);
    }
}
