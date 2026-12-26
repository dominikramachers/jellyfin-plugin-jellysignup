using Jellyfin.Plugin.JellySignup.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Api;

public sealed class SettingsDto
{
    public bool Enabled { get; set; }
    public string? PublicUrl { get; set; }
    public string? ServerDisplayName { get; set; }
    public string? SeerrUrl { get; set; }
    public string? SeerrApiKey { get; set; }
    public bool HasSeerrApiKey { get; set; }
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; }
    public string? SmtpSecurity { get; set; }
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }
    public bool HasSmtpPassword { get; set; }
    public string? SmtpFrom { get; set; }
    public string? SmtpSenderName { get; set; }
}

public sealed class InviteCreateDto
{
    public string? Note { get; set; }
    public int Days { get; set; } = 14;
    public int MaxUses { get; set; } = 1;
}

public sealed class TestMailDto
{
    public string? To { get; set; }
}

// Antworten ohne Passwort-Hash, Code-Hash und Token-Hash.
public sealed record RequestView(Guid Id, string Username, string Email, string DisplayName, string Message, string Status, DateTime CreatedUtc);

public sealed record InviteView(Guid Id, string Hint, string Note, DateTime ExpiresUtc, int Uses, int MaxUses, bool Revoked);

public sealed record InviteCreated(string Code, string Link);

public sealed record ActionReply(bool Success, string Message);

[ApiController]
[Route("JellySignup/Admin")]
[Authorize(Policy = "RequiresElevation")]
public class SignupAdminController : ControllerBase
{
    private readonly SignupStore _store;
    private readonly SecretStore _secrets;
    private readonly MailService _mail;
    private readonly SeerrClient _seerr;
    private readonly LoginButton _button;
    private readonly HashTestService _hashTest;
    private readonly ILogger<SignupAdminController> _logger;

    public SignupAdminController(
        SignupStore store,
        SecretStore secrets,
        MailService mail,
        SeerrClient seerr,
        LoginButton button,
        HashTestService hashTest,
        ILogger<SignupAdminController> logger)
    {
        _store = store;
        _secrets = secrets;
        _mail = mail;
        _seerr = seerr;
        _button = button;
        _hashTest = hashTest;
        _logger = logger;
    }

    [HttpGet("Requests")]
    public ActionResult<IEnumerable<RequestView>> Requests() =>
        Ok(_store.GetRequests().Select(r => new RequestView(r.Id, r.Username, r.Email, r.DisplayName, r.Message, r.Status, r.CreatedUtc)));

    [HttpDelete("Requests/{id}")]
    public ActionResult DeleteRequest([FromRoute] Guid id)
    {
        _store.DeleteRequest(id);
        return NoContent();
    }

    [HttpGet("Invites")]
    public ActionResult<IEnumerable<InviteView>> Invites() =>
        Ok(_store.GetInvites().Select(i => new InviteView(i.Id, i.Hint, i.Note, i.ExpiresUtc, i.Uses, i.MaxUses, i.Revoked)));

    [HttpPost("Invites")]
    public ActionResult<InviteCreated> CreateInvite([FromBody] InviteCreateDto dto)
    {
        var note = dto.Note?.Trim() ?? string.Empty;
        var code = _store.CreateInvite(note, Math.Clamp(dto.Days, 1, 365), Math.Clamp(dto.MaxUses, 1, 25));
        var url = Plugin.Instance!.Configuration.PublicUrl;
        var link = string.IsNullOrEmpty(url) ? string.Empty : url + "/JellySignup/Signup#code=" + code;
        return Ok(new InviteCreated(code, link));
    }

    [HttpPost("Invites/{id}/Revoke")]
    public ActionResult Revoke([FromRoute] Guid id)
    {
        _store.RevokeInvite(id);
        return NoContent();
    }

    [HttpGet("Settings")]
    public ActionResult<SettingsDto> GetSettings()
    {
        var c = Plugin.Instance!.Configuration;
        var s = _secrets.Get();
        return Ok(new SettingsDto
        {
            Enabled = c.RegistrationEnabled,
            PublicUrl = c.PublicUrl,
            ServerDisplayName = c.ServerDisplayName,
            SeerrUrl = c.SeerrUrl,
            HasSeerrApiKey = s.SeerrApiKey.Length > 0,
            SmtpHost = c.SmtpHost,
            SmtpPort = c.SmtpPort,
            SmtpSecurity = c.SmtpSecurity,
            SmtpUser = c.SmtpUser,
            HasSmtpPassword = s.SmtpPassword.Length > 0,
            SmtpFrom = c.SmtpFrom,
            SmtpSenderName = c.SmtpSenderName
        });
    }

    [HttpPut("Settings")]
    public ActionResult<ActionReply> PutSettings([FromBody] SettingsDto dto)
    {
        var publicUrl = (dto.PublicUrl ?? string.Empty).Trim().TrimEnd('/');
        var seerrUrl = (dto.SeerrUrl ?? string.Empty).Trim().TrimEnd('/');
        if (publicUrl.Length > 0 && !(Uri.TryCreate(publicUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps))
        {
            return Ok(new ActionReply(false, "Die öffentliche Adresse muss mit https:// beginnen."));
        }

        if (seerrUrl.Length > 0 && !(Uri.TryCreate(seerrUrl, UriKind.Absolute, out var su) && (su.Scheme == Uri.UriSchemeHttp || su.Scheme == Uri.UriSchemeHttps)))
        {
            return Ok(new ActionReply(false, "Die Seerr-Adresse ist ungültig."));
        }

        var plugin = Plugin.Instance!;
        var c = plugin.Configuration;
        c.PublicUrl = publicUrl;
        c.SeerrUrl = seerrUrl;
        c.ServerDisplayName = string.IsNullOrWhiteSpace(dto.ServerDisplayName) ? "Jellyfin" : dto.ServerDisplayName.Trim();
        c.SmtpHost = dto.SmtpHost?.Trim() ?? string.Empty;
        c.SmtpPort = dto.SmtpPort is > 0 and < 65536 ? dto.SmtpPort : 587;
        c.SmtpSecurity = dto.SmtpSecurity is "ssl" or "none" ? dto.SmtpSecurity : "starttls";
        c.SmtpUser = dto.SmtpUser?.Trim() ?? string.Empty;
        c.SmtpFrom = dto.SmtpFrom?.Trim() ?? string.Empty;
        c.SmtpSenderName = string.IsNullOrWhiteSpace(dto.SmtpSenderName) ? c.ServerDisplayName : dto.SmtpSenderName.Trim();

        // Leere Geheimnis-Felder lassen den gespeicherten Wert stehen.
        _secrets.Update(s =>
        {
            if (!string.IsNullOrEmpty(dto.SmtpPassword))
            {
                s.SmtpPassword = dto.SmtpPassword;
            }

            if (!string.IsNullOrWhiteSpace(dto.SeerrApiKey))
            {
                s.SeerrApiKey = dto.SeerrApiKey.Trim();
            }
        });

        var complete = publicUrl.Length > 0 && MailService.IsConfigured(c);
        c.RegistrationEnabled = dto.Enabled && complete;
        plugin.SaveConfiguration();
        _button.Sync(c.RegistrationEnabled);

        return Ok(dto.Enabled && !complete
            ? new ActionReply(false, "Gespeichert, aber nicht aktiviert: Öffentliche Adresse, SMTP-Server und Absender fehlen noch.")
            : new ActionReply(true, "Gespeichert."));
    }

    [HttpPost("Settings/ImportSmtp")]
    public async Task<ActionResult<ActionReply>> ImportSmtp(CancellationToken ct)
    {
        try
        {
            await _seerr.ImportSmtpAsync(ct).ConfigureAwait(false);
            return Ok(new ActionReply(true, "SMTP-Daten aus Seerr übernommen."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: SMTP-Übernahme aus Seerr fehlgeschlagen");
            return Ok(new ActionReply(false, ex.Message));
        }
    }

    [HttpPost("TestMail")]
    public async Task<ActionResult<ActionReply>> TestMail([FromBody] TestMailDto dto, CancellationToken ct)
    {
        try
        {
            await _mail.SendAsync(dto.To?.Trim() ?? string.Empty, "JellySignup: Testmail", "Der Mailversand funktioniert.", ct).ConfigureAwait(false);
            return Ok(new ActionReply(true, "Testmail verschickt."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Testmail fehlgeschlagen");
            return Ok(new ActionReply(false, ex.Message));
        }
    }

    [HttpPost("HashTest")]
    public async Task<ActionResult<ActionReply>> HashTest()
    {
        var (success, message) = await _hashTest.RunAsync().ConfigureAwait(false);
        return Ok(new ActionReply(success, message));
    }

    /// <summary>Zeigt, welche Adresse Jellyfin sieht. 127.0.0.1 bedeutet: Proxy nicht als bekannt eingetragen.</summary>
    [HttpGet("MyIp")]
    public ActionResult<ActionReply> MyIp() =>
        Ok(new ActionReply(true, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unbekannt"));
}
