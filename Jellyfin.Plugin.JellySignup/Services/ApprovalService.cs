using Jellyfin.Plugin.JellySignup.Model;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Genehmigen und Ablehnen. Die Schritte nach dem Jellyfin-Konto lassen sich einzeln wiederholen.</summary>
public sealed class ApprovalService
{
    private readonly SignupStore _store;
    private readonly IUserManager _users;
    private readonly ISessionManager _sessions;
    private readonly SeerrClient _seerr;
    private readonly MailService _mail;
    private readonly ActivityService _activity;
    private readonly ILogger<ApprovalService> _logger;

    public ApprovalService(
        SignupStore store,
        IUserManager users,
        ISessionManager sessions,
        SeerrClient seerr,
        MailService mail,
        ActivityService activity,
        ILogger<ApprovalService> logger)
    {
        _store = store;
        _users = users;
        _sessions = sessions;
        _seerr = seerr;
        _mail = mail;
        _activity = activity;
        _logger = logger;
    }

    public async Task<(bool Success, string Message)> ApproveAsync(Guid id, Guid? profileId, CancellationToken ct)
    {
        // Status unter Sperre umsetzen, damit ein Doppelklick kein zweites Konto anlegt.
        var request = _store.Change(d =>
        {
            var r = d.Requests.FirstOrDefault(x => x.Id == id && x.Status == RequestStatus.Pending);
            if (r is not null)
            {
                r.Status = RequestStatus.Approving;
            }

            return r;
        });
        if (request is null)
        {
            return (false, "Die Anfrage ist nicht (mehr) offen.");
        }

        var profile = _store.Read(d => d.Profiles.FirstOrDefault(p => p.Id == profileId));
        try
        {
            var userId = await CreateUserAsync(request, profile).ConfigureAwait(false);
            _store.Change(d =>
            {
                var r = d.Requests.First(x => x.Id == id);
                r.Status = RequestStatus.Approved;
                r.UserId = userId;
                r.ProfileId = profile?.Id;
                r.DecidedUtc = DateTime.UtcNow;
                r.PasswordHash = string.Empty;
                r.Steps[StepName.Jellyfin] = new Step { State = StepState.Ok };
                if (profile is { PaymentEnabled: true })
                {
                    r.Steps[StepName.Payment] = new Step();
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Genehmigung fehlgeschlagen");
            _store.Change(d =>
            {
                var r = d.Requests.FirstOrDefault(x => x.Id == id);
                if (r is not null)
                {
                    r.Status = RequestStatus.Pending;
                }
            });
            return (false, "Konto wurde nicht angelegt: " + ex.Message);
        }

        await _activity.LogAsync("Registrierung genehmigt: " + request.Username).ConfigureAwait(false);
        var errors = await RunFollowUpAsync(id, ct).ConfigureAwait(false);
        return errors.Count == 0
            ? (true, "Konto für " + request.Username + " angelegt.")
            : (false, "Konto angelegt, aber nicht alles geklappt: " + string.Join(" | ", errors));
    }

    /// <summary>Seerr und Willkommensmail, soweit noch nicht erledigt.</summary>
    public async Task<List<string>> RunFollowUpAsync(Guid id, CancellationToken ct)
    {
        var errors = new List<string>();
        var request = _store.GetRequest(id);
        if (request is null || request.Status != RequestStatus.Approved || request.UserId is not Guid userId)
        {
            errors.Add("Die Anfrage ist nicht genehmigt.");
            return errors;
        }

        bool Done(string step) => request.Steps.TryGetValue(step, out var s) && s.State == StepState.Ok;
        var profile = _store.Read(d => d.Profiles.FirstOrDefault(p => p.Id == request.ProfileId));

        if (_seerr.IsConfigured && !Done(StepName.Seerr))
        {
            try
            {
                await _seerr.SetupUserAsync(userId, request.Email, profile, ct).ConfigureAwait(false);
                _store.SetStep(id, StepName.Seerr, StepState.Ok);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JellySignup: Seerr-Einrichtung fehlgeschlagen");
                _store.SetStep(id, StepName.Seerr, StepState.Error, ex.Message);
                errors.Add("Seerr: " + ex.Message);
            }
        }

        if (!Done(StepName.Mail))
        {
            try
            {
                var cfg = Plugin.Instance!.Configuration;
                await _mail.SendAsync(request.Email, cfg.ServerDisplayName + ": Dein Konto ist freigeschaltet", WelcomeText(cfg, request), ct).ConfigureAwait(false);
                _store.SetStep(id, StepName.Mail, StepState.Ok);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JellySignup: Willkommensmail fehlgeschlagen");
                _store.SetStep(id, StepName.Mail, StepState.Error, ex.Message);
                errors.Add("Mail: " + ex.Message);
            }
        }

        return errors;
    }

    public async Task<(bool Success, string Message)> RejectAsync(Guid id, string reason, bool notify, CancellationToken ct)
    {
        var request = _store.Change(d =>
        {
            var r = d.Requests.FirstOrDefault(x => x.Id == id && x.Status == RequestStatus.Pending);
            if (r is not null)
            {
                r.Status = RequestStatus.Rejected;
                r.Reason = reason;
                r.DecidedUtc = DateTime.UtcNow;
                r.PasswordHash = string.Empty;
            }

            return r;
        });
        if (request is null)
        {
            return (false, "Die Anfrage ist nicht (mehr) offen.");
        }

        await _activity.LogAsync("Registrierung abgelehnt: " + request.Username).ConfigureAwait(false);
        if (!notify)
        {
            return (true, "Abgelehnt.");
        }

        try
        {
            var cfg = Plugin.Instance!.Configuration;
            var text = "Hallo,\n\ndeine Anfrage für ein Konto bei " + cfg.ServerDisplayName + " wurde abgelehnt."
                + (reason.Length > 0 ? "\n\nBegründung: " + reason : string.Empty);
            await _mail.SendAsync(request.Email, cfg.ServerDisplayName + ": Anfrage abgelehnt", text, ct).ConfigureAwait(false);
            return (true, "Abgelehnt, Nachricht verschickt.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Ablehnungsmail fehlgeschlagen");
            return (false, "Abgelehnt, aber die E-Mail ging nicht raus: " + ex.Message);
        }
    }

    private static string WelcomeText(PluginConfiguration cfg, SignupRequest request)
    {
        var text = string.IsNullOrWhiteSpace(cfg.WelcomeText) ? PluginConfiguration.DefaultWelcomeText : cfg.WelcomeText;
        var reset = cfg.ResetEnabled ? cfg.PublicUrl + "/JellySignup/Reset" : string.Empty;
        // Zeilen ohne passende Adresse fallen weg.
        var lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')
            .Where(l => !(cfg.SeerrPublicUrl.Length == 0 && l.Contains("{seerr}", StringComparison.Ordinal)))
            .Where(l => !(reset.Length == 0 && l.Contains("{reset}", StringComparison.Ordinal)));
        return string.Join('\n', lines)
            .Replace("{jellyfin}", cfg.PublicUrl, StringComparison.Ordinal)
            .Replace("{seerr}", cfg.SeerrPublicUrl, StringComparison.Ordinal)
            .Replace("{reset}", reset, StringComparison.Ordinal)
            .Replace("{server}", cfg.ServerDisplayName, StringComparison.Ordinal)
            .Replace("{name}", request.DisplayName.Length > 0 ? request.DisplayName : request.Username, StringComparison.Ordinal)
            .Replace("{username}", request.Username, StringComparison.Ordinal);
    }

    private async Task<Guid> CreateUserAsync(SignupRequest request, Profile? profile)
    {
        if (_users.GetUserByName(request.Username) is not null)
        {
            throw new InvalidOperationException("Der Benutzername ist inzwischen vergeben.");
        }

        var template = profile?.TemplateUserId is Guid templateId
            ? _users.GetUserById(templateId) ?? throw new InvalidOperationException("Der Vorlage-Nutzer des Profils existiert nicht mehr.")
            : null;

        var user = await _users.CreateUserAsync(request.Username).ConfigureAwait(false);
        try
        {
            user.Password = request.PasswordHash;
            await _users.UpdateUserAsync(user).ConfigureAwait(false);

            var policy = _users.GetUserDto(template ?? user).Policy;
            // Nie Verwaltungsrechte übernehmen, auch nicht aus der Vorlage.
            policy.IsAdministrator = false;
            policy.IsDisabled = false;
            policy.IsHidden = true;
            policy.EnableContentDeletion = false;
            policy.EnableContentDeletionFromFolders = Array.Empty<string>();
            policy.EnableRemoteControlOfOtherUsers = false;
            policy.EnableLiveTvManagement = false;
            policy.InvalidLoginAttemptCount = 0;
            await _users.UpdatePolicyAsync(user.Id, policy).ConfigureAwait(false);

            // Zwischen Anlegen und Setzen des Hashs hat das Konto kurz kein Passwort.
            // Sitzungen, die in diesem Moment entstanden sein könnten, werden verworfen.
            await _sessions.RevokeUserTokens(user.Id, string.Empty).ConfigureAwait(false);
            return user.Id;
        }
        catch
        {
            await _users.DeleteUserAsync(user.Id).ConfigureAwait(false);
            throw;
        }
    }
}
