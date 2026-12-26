using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.JellySignup;

/// <summary>Einstellungen ohne Geheimnisse. Passwörter und Schlüssel liegen im SecretStore.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public bool RegistrationEnabled { get; set; }

    /// <summary>Feste öffentliche Adresse für alle Links in E-Mails, nie aus der Anfrage übernommen.</summary>
    public string PublicUrl { get; set; } = string.Empty;

    public string ServerDisplayName { get; set; } = "Jellyfin";

    public string SeerrUrl { get; set; } = string.Empty;

    public string SmtpHost { get; set; } = string.Empty;

    public int SmtpPort { get; set; } = 587;

    /// <summary>starttls, ssl oder none.</summary>
    public string SmtpSecurity { get; set; } = "starttls";

    public string SmtpUser { get; set; } = string.Empty;

    public string SmtpFrom { get; set; } = string.Empty;

    public string SmtpSenderName { get; set; } = "Jellyfin";
}
