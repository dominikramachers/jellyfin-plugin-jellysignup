using Jellyfin.Plugin.JellySignup.Model;
using Jellyfin.Plugin.JellySignup.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Api;

public sealed class SettingsDto
{
    public bool Enabled { get; set; }
    public bool ResetEnabled { get; set; }
    /// <summary>Fehlt der Wert, bleibt die gespeicherte Einstellung.</summary>
    public bool? LoginDesign { get; set; }
    public string? PublicUrl { get; set; }
    public string? ServerDisplayName { get; set; }
    public string? SeerrUrl { get; set; }
    public string? SeerrPublicUrl { get; set; }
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
    public bool NotifyPush { get; set; }
    public bool NotifyEmail { get; set; }
    public string? AdminEmails { get; set; }
    public string? WebhookUrl { get; set; }
    public bool HasWebhookUrl { get; set; }
    public string? WelcomeText { get; set; }
    public string? PrivacyNote { get; set; }
    public int MaxOpenRequests { get; set; }
}

public sealed class InviteCreateDto
{
    public string? Note { get; set; }
    public int Days { get; set; } = 14;
    public int MaxUses { get; set; } = 1;
    public Guid? ProfileId { get; set; }
}

public sealed class TestMailDto
{
    public string? To { get; set; }
}

public sealed class ApproveDto
{
    public Guid? ProfileId { get; set; }
}

public sealed class RejectDto
{
    public string? Reason { get; set; }
    public bool Notify { get; set; }
}

public sealed class PaymentStepDto
{
    public bool Success { get; set; }
    public string? Message { get; set; }
}

// Antworten ohne Passwort-Hash, Code-Hash und Token-Hash.
public sealed record RequestView(
    Guid Id,
    string Username,
    string Email,
    string DisplayName,
    string Message,
    string Status,
    DateTime CreatedUtc,
    DateTime? DecidedUtc,
    string Reason,
    Guid? ProfileId,
    Guid? UserId,
    Dictionary<string, Step> Steps);

public sealed record InviteView(Guid Id, string Hint, string Note, DateTime ExpiresUtc, int Uses, int MaxUses, bool Revoked, Guid? ProfileId);

public sealed record InviteCreated(string Code, string Link);

public sealed record UserView(Guid Id, string Name);

public sealed record CountView(int Open);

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
    private readonly ApprovalService _approval;
    private readonly NotificationService _notifications;
    private readonly IUserManager _users;
    private readonly ILogger<SignupAdminController> _logger;

    public SignupAdminController(
        SignupStore store,
        SecretStore secrets,
        MailService mail,
        SeerrClient seerr,
        LoginButton button,
        HashTestService hashTest,
        ApprovalService approval,
        NotificationService notifications,
        IUserManager users,
        ILogger<SignupAdminController> logger)
    {
        _store = store;
        _secrets = secrets;
        _mail = mail;
        _seerr = seerr;
        _button = button;
        _hashTest = hashTest;
        _approval = approval;
        _notifications = notifications;
        _users = users;
        _logger = logger;
    }

    [HttpGet("Requests")]
    public ActionResult<IEnumerable<RequestView>> Requests() =>
        Ok(_store.Read(d => d.Requests
            .OrderByDescending(r => r.CreatedUtc)
            .Select(r => new RequestView(r.Id, r.Username, r.Email, r.DisplayName, r.Message, r.Status, r.CreatedUtc, r.DecidedUtc, r.Reason, r.ProfileId, r.UserId, r.Steps))
            .ToList()));

    [HttpGet("Count")]
    public ActionResult<CountView> Count() =>
        Ok(new CountView(_store.Read(d => d.Requests.Count(r => r.Status == RequestStatus.Pending))));

    [HttpPost("Requests/{id}/Approve")]
    public async Task<ActionResult<ActionReply>> Approve([FromRoute] Guid id, [FromBody] ApproveDto dto, CancellationToken ct)
    {
        var (success, message) = await _approval.ApproveAsync(id, dto.ProfileId, ct).ConfigureAwait(false);
        return Ok(new ActionReply(success, message));
    }

    [HttpPost("Requests/{id}/Reject")]
    public async Task<ActionResult<ActionReply>> Reject([FromRoute] Guid id, [FromBody] RejectDto dto, CancellationToken ct)
    {
        var reason = dto.Reason?.Trim() ?? string.Empty;
        var (success, message) = await _approval.RejectAsync(id, reason.Length > 500 ? reason[..500] : reason, dto.Notify, ct).ConfigureAwait(false);
        return Ok(new ActionReply(success, message));
    }

    [HttpPost("Requests/{id}/Retry")]
    public async Task<ActionResult<ActionReply>> Retry([FromRoute] Guid id, CancellationToken ct)
    {
        var errors = await _approval.RunFollowUpAsync(id, ct).ConfigureAwait(false);
        return Ok(errors.Count == 0 ? new ActionReply(true, "Erledigt.") : new ActionReply(false, string.Join(" | ", errors)));
    }

    /// <summary>Den Zahlungsstatus legt die Admin-Seite direkt beim anderen Plugin an und meldet das Ergebnis hier.</summary>
    [HttpPost("Requests/{id}/PaymentStep")]
    public ActionResult PaymentStep([FromRoute] Guid id, [FromBody] PaymentStepDto dto)
    {
        _store.SetStep(id, StepName.Payment, dto.Success ? StepState.Ok : StepState.Error, dto.Message ?? string.Empty);
        return NoContent();
    }

    [HttpDelete("Requests/{id}")]
    public ActionResult DeleteRequest([FromRoute] Guid id)
    {
        _store.Change(d => d.Requests.RemoveAll(r => r.Id == id && r.Status != RequestStatus.Approving));
        return NoContent();
    }

    [HttpGet("Users")]
    public ActionResult<IEnumerable<UserView>> Users() =>
        Ok(_users.GetUsers()
            .Where(u => !_users.GetUserDto(u).Policy.IsAdministrator)
            .Select(u => new UserView(u.Id, u.Username))
            .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .ToList());

    [HttpGet("Profiles")]
    public ActionResult<IEnumerable<Profile>> Profiles() =>
        Ok(_store.Read(d => d.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList()));

    [HttpPost("Profiles")]
    public ActionResult<ActionReply> SaveProfile([FromBody] Profile profile)
    {
        profile.Name = profile.Name?.Trim() ?? string.Empty;
        if (profile.Name.Length is 0 or > 60)
        {
            return Ok(new ActionReply(false, "Das Profil braucht einen Namen (höchstens 60 Zeichen)."));
        }

        if (profile.TemplateUserId is Guid template)
        {
            var user = _users.GetUserById(template);
            if (user is null || _users.GetUserDto(user).Policy.IsAdministrator)
            {
                return Ok(new ActionReply(false, "Als Vorlage geht nur ein vorhandener Nutzer ohne Admin-Rechte."));
            }
        }

        profile.SeerrPermissions &= SeerrClient.AllowedPermissions;
        profile.PaymentAmount = Math.Max(0, profile.PaymentAmount);
        profile.PaymentDueDay = Math.Clamp(profile.PaymentDueDay, 1, 31);
        _store.Change(d =>
        {
            if (profile.Id == Guid.Empty)
            {
                profile.Id = Guid.NewGuid();
            }

            d.Profiles.RemoveAll(p => p.Id == profile.Id);
            d.Profiles.Add(profile);
        });
        return Ok(new ActionReply(true, "Profil gespeichert."));
    }

    [HttpDelete("Profiles/{id}")]
    public ActionResult DeleteProfile([FromRoute] Guid id)
    {
        _store.Change(d => d.Profiles.RemoveAll(p => p.Id == id));
        return NoContent();
    }

    [HttpGet("Invites")]
    public ActionResult<IEnumerable<InviteView>> Invites() =>
        Ok(_store.Read(d => d.Invites
            .OrderByDescending(i => i.CreatedUtc)
            .Select(i => new InviteView(i.Id, i.Hint, i.Note, i.ExpiresUtc, i.Uses, i.MaxUses, i.Revoked, i.ProfileId))
            .ToList()));

    [HttpPost("Invites")]
    public ActionResult<InviteCreated> CreateInvite([FromBody] InviteCreateDto dto)
    {
        var note = dto.Note?.Trim() ?? string.Empty;
        var code = _store.CreateInvite(note, Math.Clamp(dto.Days, 1, 365), Math.Clamp(dto.MaxUses, 1, 25), dto.ProfileId);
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
            ResetEnabled = c.ResetEnabled,
            LoginDesign = c.LoginDesign,
            PublicUrl = c.PublicUrl,
            ServerDisplayName = c.ServerDisplayName,
            SeerrUrl = c.SeerrUrl,
            SeerrPublicUrl = c.SeerrPublicUrl,
            HasSeerrApiKey = s.SeerrApiKey.Length > 0,
            SmtpHost = c.SmtpHost,
            SmtpPort = c.SmtpPort,
            SmtpSecurity = c.SmtpSecurity,
            SmtpUser = c.SmtpUser,
            HasSmtpPassword = s.SmtpPassword.Length > 0,
            SmtpFrom = c.SmtpFrom,
            SmtpSenderName = c.SmtpSenderName,
            NotifyPush = c.NotifyPush,
            NotifyEmail = c.NotifyEmail,
            AdminEmails = c.AdminEmails,
            HasWebhookUrl = s.WebhookUrl.Length > 0,
            WelcomeText = string.IsNullOrWhiteSpace(c.WelcomeText) ? PluginConfiguration.DefaultWelcomeText : c.WelcomeText,
            PrivacyNote = c.PrivacyNote,
            MaxOpenRequests = c.MaxOpenRequests
        });
    }

    [HttpPut("Settings")]
    public ActionResult<ActionReply> PutSettings([FromBody] SettingsDto dto)
    {
        var publicUrl = (dto.PublicUrl ?? string.Empty).Trim().TrimEnd('/');
        var seerrUrl = (dto.SeerrUrl ?? string.Empty).Trim().TrimEnd('/');
        var seerrPublic = (dto.SeerrPublicUrl ?? string.Empty).Trim().TrimEnd('/');
        var webhook = (dto.WebhookUrl ?? string.Empty).Trim();
        if (publicUrl.Length > 0 && !IsUrl(publicUrl, true))
        {
            return Ok(new ActionReply(false, "Die öffentliche Adresse muss mit https:// beginnen."));
        }

        if ((seerrUrl.Length > 0 && !IsUrl(seerrUrl, false)) || (seerrPublic.Length > 0 && !IsUrl(seerrPublic, false)))
        {
            return Ok(new ActionReply(false, "Die Seerr-Adresse ist ungültig."));
        }

        if (webhook.Length > 0 && !IsUrl(webhook, false))
        {
            return Ok(new ActionReply(false, "Die Webhook-Adresse ist ungültig."));
        }

        var plugin = Plugin.Instance!;
        var c = plugin.Configuration;
        c.PublicUrl = publicUrl;
        c.SeerrUrl = seerrUrl;
        c.SeerrPublicUrl = seerrPublic;
        c.ServerDisplayName = string.IsNullOrWhiteSpace(dto.ServerDisplayName) ? "Jellyfin" : dto.ServerDisplayName.Trim();
        c.SmtpHost = dto.SmtpHost?.Trim() ?? string.Empty;
        c.SmtpPort = dto.SmtpPort is > 0 and < 65536 ? dto.SmtpPort : 587;
        c.SmtpSecurity = dto.SmtpSecurity is "ssl" or "none" ? dto.SmtpSecurity : "starttls";
        c.SmtpUser = dto.SmtpUser?.Trim() ?? string.Empty;
        c.SmtpFrom = dto.SmtpFrom?.Trim() ?? string.Empty;
        c.SmtpSenderName = string.IsNullOrWhiteSpace(dto.SmtpSenderName) ? c.ServerDisplayName : dto.SmtpSenderName.Trim();
        c.NotifyPush = dto.NotifyPush;
        c.NotifyEmail = dto.NotifyEmail;
        c.AdminEmails = dto.AdminEmails?.Trim() ?? string.Empty;
        c.WelcomeText = dto.WelcomeText == PluginConfiguration.DefaultWelcomeText ? string.Empty : dto.WelcomeText?.Trim() ?? string.Empty;
        c.PrivacyNote = dto.PrivacyNote?.Trim() ?? string.Empty;
        c.MaxOpenRequests = dto.MaxOpenRequests is > 0 and <= 500 ? dto.MaxOpenRequests : 25;
        c.LoginDesign = dto.LoginDesign ?? c.LoginDesign;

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

            if (webhook.Length > 0)
            {
                s.WebhookUrl = webhook;
            }
        });

        var complete = publicUrl.Length > 0 && MailService.IsConfigured(c);
        c.RegistrationEnabled = dto.Enabled && complete;
        c.ResetEnabled = dto.ResetEnabled && complete;
        plugin.SaveConfiguration();
        _button.Sync(c);

        return Ok((dto.Enabled || dto.ResetEnabled) && !complete
            ? new ActionReply(false, "Gespeichert, aber nicht aktiviert: Öffentliche Adresse, SMTP-Server und Absender fehlen noch.")
            : new ActionReply(true, "Gespeichert."));
    }

    [HttpPost("Settings/ImportSmtp")]
    public Task<ActionResult<ActionReply>> ImportSmtp(CancellationToken ct) =>
        Try(() => _seerr.ImportSmtpAsync(ct), "SMTP-Daten aus Seerr übernommen.", "SMTP-Übernahme aus Seerr");

    [HttpPost("TestMail")]
    public Task<ActionResult<ActionReply>> TestMail([FromBody] TestMailDto dto, CancellationToken ct) =>
        Try(() => _mail.SendAsync(dto.To?.Trim() ?? string.Empty, "JellySignup: Testmail", "Der Mailversand funktioniert.", ct), "Testmail verschickt.", "Testmail");

    [HttpPost("TestPush")]
    public Task<ActionResult<ActionReply>> TestPush(CancellationToken ct) =>
        Try(() => _notifications.SendPushAsync("Testmeldung: Der Push funktioniert.", 0, ct), "Test-Push verschickt.", "Test-Push");

    [HttpPost("TestAdminMail")]
    public Task<ActionResult<ActionReply>> TestAdminMail(CancellationToken ct) =>
        Try(() => _notifications.SendAdminMailAsync("Testmeldung: Die E-Mail an die Admins funktioniert.", ct), "Testmail an die Admins verschickt.", "Admin-Testmail");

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

    private static bool IsUrl(string value, bool httpsOnly) =>
        Uri.TryCreate(value, UriKind.Absolute, out var u)
        && (u.Scheme == Uri.UriSchemeHttps || (!httpsOnly && u.Scheme == Uri.UriSchemeHttp));

    private async Task<ActionResult<ActionReply>> Try(Func<Task> action, string ok, string what)
    {
        try
        {
            await action().ConfigureAwait(false);
            return Ok(new ActionReply(true, ok));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: {What} fehlgeschlagen", what);
            return Ok(new ActionReply(false, ex.Message));
        }
    }
}
