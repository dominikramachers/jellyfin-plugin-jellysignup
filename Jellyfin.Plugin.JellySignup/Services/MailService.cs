using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Jellyfin.Plugin.JellySignup.Services;

public sealed class MailService
{
    private readonly SecretStore _secrets;

    public MailService(SecretStore secrets)
    {
        _secrets = secrets;
    }

    public static bool IsConfigured(PluginConfiguration cfg) =>
        !string.IsNullOrWhiteSpace(cfg.SmtpHost) && !string.IsNullOrWhiteSpace(cfg.SmtpFrom);

    public async Task SendAsync(string to, string subject, string text, CancellationToken ct)
    {
        var cfg = Plugin.Instance!.Configuration;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(cfg.SmtpSenderName, cfg.SmtpFrom));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = text };

        var security = cfg.SmtpSecurity switch
        {
            "ssl" => SecureSocketOptions.SslOnConnect,
            "none" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls
        };

        using var client = new SmtpClient { Timeout = 20000 };
        await client.ConnectAsync(cfg.SmtpHost, cfg.SmtpPort, security, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(cfg.SmtpUser))
        {
            await client.AuthenticateAsync(cfg.SmtpUser, _secrets.Get().SmtpPassword, ct).ConfigureAwait(false);
        }

        await client.SendAsync(message, ct).ConfigureAwait(false);
        await client.DisconnectAsync(true, ct).ConfigureAwait(false);
    }
}
