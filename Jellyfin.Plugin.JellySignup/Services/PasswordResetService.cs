using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellySignup.Model;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Passwort zurücksetzen per E-Mail. Nie für Admins, gesperrte Konten oder externe Anmeldung.</summary>
public sealed class PasswordResetService
{
    private const string DefaultProvider = "Jellyfin.Server.Implementations.Users.DefaultAuthenticationProvider";

    private readonly SignupStore _store;
    private readonly IUserManager _users;
    private readonly ISessionManager _sessions;
    private readonly SeerrClient _seerr;
    private readonly MailService _mail;
    private readonly ActivityService _activity;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        SignupStore store,
        IUserManager users,
        ISessionManager sessions,
        SeerrClient seerr,
        MailService mail,
        ActivityService activity,
        ILogger<PasswordResetService> logger)
    {
        _store = store;
        _users = users;
        _sessions = sessions;
        _seerr = seerr;
        _mail = mail;
        _activity = activity;
        _logger = logger;
    }

    /// <summary>Verschickt den Link, wenn es ein passendes Konto gibt. Der Aufrufer erfährt nichts darüber.</summary>
    public async Task RequestAsync(string login, CancellationToken ct)
    {
        try
        {
            var seerrUsers = await SeerrUsersAsync(ct).ConfigureAwait(false);
            User? user = null;
            if (login.Contains('@', StringComparison.Ordinal))
            {
                var id = seerrUsers.FirstOrDefault(u => string.Equals(u.Email, login, StringComparison.OrdinalIgnoreCase))?.JellyfinId;
                if (Guid.TryParse(id, out var fromSeerr))
                {
                    user = _users.GetUserById(fromSeerr);
                }

                var request = _store.Read(d => d.Requests.LastOrDefault(r => r.UserId != null && string.Equals(r.Email, login, StringComparison.OrdinalIgnoreCase)));
                if (user is null && request?.UserId is Guid fromRequest)
                {
                    user = _users.GetUserById(fromRequest);
                }
            }

            user ??= _users.GetUserByName(login);
            if (user is null || !IsEligible(user))
            {
                return;
            }

            var email = EmailOf(user.Id, seerrUsers);
            if (email is null)
            {
                return;
            }

            var token = Tokens.NewToken();
            var userId = user.Id;
            var issued = _store.Change(d =>
            {
                // Höchstens ein Link je Konto in 5 Minuten, auch bei wechselnden Absenderadressen.
                if (d.Resets.Any(r => r.UserId == userId && r.ExpiresUtc > DateTime.UtcNow.AddMinutes(25)))
                {
                    return false;
                }

                d.Resets.RemoveAll(r => r.UserId == userId);
                d.Resets.Add(new ResetToken { UserId = userId, TokenHash = Tokens.Hash(token), ExpiresUtc = DateTime.UtcNow.AddMinutes(30) });
                return true;
            });
            if (!issued)
            {
                return;
            }

            var cfg = Plugin.Instance!.Configuration;
            var text = "Hallo,\n\nfür dein Konto bei " + cfg.ServerDisplayName + " wurde ein neues Passwort angefordert. Der Link gilt 30 Minuten und nur einmal:\n\n"
                + cfg.PublicUrl + "/JellySignup/Reset#token=" + token + "\n\nWarst du das nicht, ignoriere diese Nachricht.";
            await _mail.SendAsync(email, cfg.ServerDisplayName + ": Passwort zurücksetzen", text, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Reset-Anforderung fehlgeschlagen");
        }
    }

    public async Task<(bool Success, string Message)> ResetAsync(string token, string password, CancellationToken ct)
    {
        const string Invalid = "Der Link ist ungültig oder abgelaufen.";
        var hash = Tokens.Hash(token);
        var entry = _store.Read(d => d.Resets.FirstOrDefault(r => r.TokenHash == hash && r.ExpiresUtc > DateTime.UtcNow));
        var user = entry is null ? null : _users.GetUserById(entry.UserId);
        if (user is null || !IsEligible(user))
        {
            return (false, Invalid);
        }

        if (password.Length < 10 || password.Length > 128 || string.Equals(password, user.Username, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Passwort: mindestens 10 Zeichen und nicht gleich dem Benutzernamen.");
        }

        // Token erst jetzt verbrauchen, und nur einer kann gewinnen.
        if (_store.Change(d => d.Resets.RemoveAll(r => r.TokenHash == hash)) == 0)
        {
            return (false, Invalid);
        }

        await _users.ChangePassword(user.Id, password).ConfigureAwait(false);
        await _sessions.RevokeUserTokens(user.Id, string.Empty).ConfigureAwait(false);
        await _activity.LogAsync("Passwort per E-Mail-Link geändert: " + user.Username).ConfigureAwait(false);

        try
        {
            var email = EmailOf(user.Id, await SeerrUsersAsync(ct).ConfigureAwait(false));
            if (email is not null)
            {
                var cfg = Plugin.Instance!.Configuration;
                await _mail.SendAsync(email, cfg.ServerDisplayName + ": Passwort geändert", "Hallo,\n\ndein Passwort wurde gerade geändert. Alle Geräte wurden abgemeldet.\n\nWarst du das nicht, melde dich beim Administrator.", ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JellySignup: Info-Mail nach Reset fehlgeschlagen");
        }

        return (true, "Dein Passwort ist geändert. Du kannst dich jetzt anmelden.");
    }

    private bool IsEligible(User user)
    {
        var policy = _users.GetUserDto(user).Policy;
        return !policy.IsAdministrator && !policy.IsDisabled
            && string.Equals(policy.AuthenticationProviderId, DefaultProvider, StringComparison.Ordinal);
    }

    private string? EmailOf(Guid userId, IReadOnlyList<SeerrUser> seerrUsers)
    {
        var id = userId.ToString("N");
        var email = seerrUsers.FirstOrDefault(u => u.JellyfinId == id)?.Email;
        if (email is null || !email.Contains('@', StringComparison.Ordinal))
        {
            email = _store.Read(d => d.Requests.LastOrDefault(r => r.UserId == userId))?.Email;
        }

        return email is not null && email.Contains('@', StringComparison.Ordinal) ? email : null;
    }

    private async Task<IReadOnlyList<SeerrUser>> SeerrUsersAsync(CancellationToken ct)
    {
        if (!_seerr.IsConfigured)
        {
            return Array.Empty<SeerrUser>();
        }

        try
        {
            return await _seerr.GetUsersAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JellySignup: Seerr nicht erreichbar, Adresse kommt aus den Anfragen");
            return Array.Empty<SeerrUser>();
        }
    }
}
