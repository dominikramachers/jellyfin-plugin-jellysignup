using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.JellySignup;

/// <summary>Einstellungen ohne Geheimnisse. Passwörter, Schlüssel und Webhook liegen im SecretStore.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public const string DefaultWelcomeText =
        "Hallo {name},\n\ndein Konto bei {server} ist freigeschaltet.\n\nBenutzername: {username}\nAnmelden: {jellyfin}\nWünsche anfragen: {seerr}\n\n"
        + "Das Passwort ist das, das du bei der Registrierung gewählt hast.\n"
        + "Am Fernseher oder Handy: Jellyfin-App installieren, als Serveradresse {jellyfin} eintragen und anmelden.\n"
        + "Passwort vergessen: {reset}";

    public bool RegistrationEnabled { get; set; }

    public bool ResetEnabled { get; set; }

    /// <summary>Anmeldeseite (und damit auch die eigenen Seiten) als Glas-Karte gestalten.</summary>
    public bool LoginDesign { get; set; } = true;

    /// <summary>Feste öffentliche Adresse für alle Links in E-Mails, nie aus der Anfrage übernommen.</summary>
    public string PublicUrl { get; set; } = string.Empty;

    public string ServerDisplayName { get; set; } = "Jellyfin";

    /// <summary>Adresse, unter der das Plugin Seerr erreicht.</summary>
    public string SeerrUrl { get; set; } = string.Empty;

    /// <summary>Adresse von Seerr für die Nutzer (Willkommensmail).</summary>
    public string SeerrPublicUrl { get; set; } = string.Empty;

    public string SmtpHost { get; set; } = string.Empty;

    public int SmtpPort { get; set; } = 587;

    /// <summary>starttls, ssl oder none.</summary>
    public string SmtpSecurity { get; set; } = "starttls";

    public string SmtpUser { get; set; } = string.Empty;

    public string SmtpFrom { get; set; } = string.Empty;

    public string SmtpSenderName { get; set; } = "Jellyfin";

    public bool NotifyPush { get; set; }

    public bool NotifyEmail { get; set; }

    public string AdminEmails { get; set; } = string.Empty;

    /// <summary>Leer bedeutet: Standardtext.</summary>
    public string WelcomeText { get; set; } = string.Empty;

    public string PrivacyNote { get; set; } = string.Empty;

    public int MaxOpenRequests { get; set; } = 25;
}
