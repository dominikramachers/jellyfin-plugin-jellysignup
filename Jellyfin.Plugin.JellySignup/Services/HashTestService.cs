using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Cryptography;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Prüft, ob ein vorab gespeicherter Passwort-Hash für die Anmeldung taugt. Der Testnutzer wird sofort gelöscht.</summary>
public sealed class HashTestService
{
    private readonly IUserManager _users;
    private readonly ICryptoProvider _crypto;
    private readonly ILogger<HashTestService> _logger;

    public HashTestService(IUserManager users, ICryptoProvider crypto, ILogger<HashTestService> logger)
    {
        _users = users;
        _crypto = crypto;
        _logger = logger;
    }

    public async Task<(bool Success, string Message)> RunAsync()
    {
        var name = "jellysignup-test-" + Guid.NewGuid().ToString("N")[..8];
        var password = Tokens.NewToken();
        Guid? id = null;
        try
        {
            var hash = _crypto.CreatePasswordHash(password).ToString();
            var user = await _users.CreateUserAsync(name).ConfigureAwait(false);
            id = user.Id;
            user.Password = hash;
            await _users.UpdateUserAsync(user).ConfigureAwait(false);
            var result = await _users.AuthenticateUser(name, password, "127.0.0.1", false).ConfigureAwait(false);
            return result is null
                ? (false, "Anmeldung mit dem gesetzten Hash ist fehlgeschlagen.")
                : (true, "Bestanden: Anmeldung mit dem vorab erzeugten Hash funktioniert.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Hash-Test fehlgeschlagen");
            return (false, "Fehler: " + ex.Message);
        }
        finally
        {
            if (id is Guid created)
            {
                await _users.DeleteUserAsync(created).ConfigureAwait(false);
            }
        }
    }
}
