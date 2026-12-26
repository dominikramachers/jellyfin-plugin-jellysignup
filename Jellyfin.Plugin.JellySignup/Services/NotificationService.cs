using System.Collections.Concurrent;
using System.Net.Http.Json;
using Jellyfin.Plugin.JellySignup.Model;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Popup an Admin-Sitzungen sowie Push und E-Mail, gesammelt höchstens alle zehn Minuten.</summary>
public sealed class NotificationService : BackgroundService
{
    private static readonly TimeSpan Throttle = TimeSpan.FromMinutes(10);

    private readonly SignupStore _store;
    private readonly SecretStore _secrets;
    private readonly MailService _mail;
    private readonly ISessionManager _sessions;
    private readonly IUserManager _users;
    private readonly IHttpClientFactory _http;
    private readonly ActivityService _activity;
    private readonly ILogger<NotificationService> _logger;
    private readonly ConcurrentDictionary<string, DateTime> _popups = new();
    private DateTime _lastSent = DateTime.MinValue;
    private volatile string? _waiting;

    public NotificationService(
        SignupStore store,
        SecretStore secrets,
        MailService mail,
        ISessionManager sessions,
        IUserManager users,
        IHttpClientFactory http,
        ActivityService activity,
        ILogger<NotificationService> logger)
    {
        _store = store;
        _secrets = secrets;
        _mail = mail;
        _sessions = sessions;
        _users = users;
        _http = http;
        _activity = activity;
        _logger = logger;
    }

    public async Task NewRequestAsync(string username)
    {
        _waiting = username;
        await _activity.LogAsync("Neue Registrierungsanfrage: " + username).ConfigureAwait(false);
    }

    public async Task SendPushAsync(string message, int open, CancellationToken ct)
    {
        var url = _secrets.Get().WebhookUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("Keine Webhook-Adresse gespeichert.");
        }

        using var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);
        var title = Plugin.Instance!.Configuration.ServerDisplayName + ": Registrierung";
        using var response = await client.PostAsJsonAsync(url, new { title, message, open }, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public async Task SendAdminMailAsync(string message, CancellationToken ct)
    {
        var cfg = Plugin.Instance!.Configuration;
        var recipients = cfg.AdminEmails.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (recipients.Length == 0)
        {
            throw new InvalidOperationException("Keine Empfängeradresse gespeichert.");
        }

        foreach (var to in recipients)
        {
            await _mail.SendAsync(to, cfg.ServerDisplayName + ": Registrierung", message, ct).ConfigureAwait(false);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken).ConfigureAwait(false);
                try
                {
                    await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "JellySignup: Benachrichtigung fehlgeschlagen");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server wird beendet.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null)
        {
            return;
        }

        var open = _store.Read(d => d.Requests.Where(r => r.Status == RequestStatus.Pending).ToList());
        if (open.Count == 0)
        {
            _waiting = null;
            return;
        }

        await SendPopupsAsync(open, ct).ConfigureAwait(false);

        var username = _waiting;
        if (username is null || DateTime.UtcNow - _lastSent < Throttle)
        {
            return;
        }

        _waiting = null;
        _lastSent = DateTime.UtcNow;
        var message = open.Count == 1
            ? "Neue Anfrage von " + username + ". Prüfen im Dashboard unter Registrierung."
            : open.Count + " offene Anfragen, zuletzt von " + username + ". Prüfen im Dashboard unter Registrierung.";

        // Push und Mail unabhängig voneinander: ein Fehler stoppt den anderen Weg nicht.
        if (cfg.NotifyPush)
        {
            try
            {
                await SendPushAsync(message, open.Count, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JellySignup: Push fehlgeschlagen");
            }
        }

        if (cfg.NotifyEmail)
        {
            try
            {
                await SendAdminMailAsync(message, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JellySignup: Admin-Mail fehlgeschlagen");
            }
        }
    }

    private async Task SendPopupsAsync(List<SignupRequest> open, CancellationToken ct)
    {
        var newest = open.Max(r => r.ConfirmedUtc ?? r.CreatedUtc);
        foreach (var s in _sessions.Sessions.ToList())
        {
            if (!s.IsActive || !s.SupportsRemoteControl || s.UserId == Guid.Empty
                || (_popups.TryGetValue(s.Id, out var seen) && seen >= newest))
            {
                continue;
            }

            var user = _users.GetUserById(s.UserId);
            if (user is null || !_users.GetUserDto(user).Policy.IsAdministrator)
            {
                continue;
            }

            var command = new MessageCommand
            {
                Header = "Registrierung",
                Text = open.Count == 1 ? "1 Anfrage wartet auf Genehmigung." : open.Count + " Anfragen warten auf Genehmigung.",
                TimeoutMs = 10000
            };
            await _sessions.SendMessageCommand(s.Id, s.Id, command, ct).ConfigureAwait(false);
            _popups[s.Id] = DateTime.UtcNow;
        }
    }
}
