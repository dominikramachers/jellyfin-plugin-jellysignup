using System.Text.RegularExpressions;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Branding;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Pflegt die markierten Blöcke im Login-Disclaimer (Button, Link) und im eigenen CSS (Design).</summary>
public sealed class LoginButton
{
    private const string Start = "<!-- jellysignup:start -->";
    private const string End = "<!-- jellysignup:end -->";
    private const string CssStart = "/* jellysignup:start */";
    private const string CssEnd = "/* jellysignup:end */";

    private const string Button =
        "<div style=\"text-align:center;margin-top:1em\"><a href=\"../JellySignup/Signup\" class=\"raised button-submit emby-button\" style=\"display:inline-block;padding:.8em 2em;text-decoration:none\">Konto erstellen</a></div>";

    private const string ResetLink =
        "<div style=\"text-align:center;margin-top:1em\"><a href=\"../JellySignup/Reset\" class=\"button-link emby-button\">Passwort vergessen?</a></div>";

    // Jellyfins eigener Knopf schreibt eine PIN-Datei auf den Server und hilft externen Nutzern nicht.
    private const string HideForgot = "#loginPage#loginPage .btnForgotPassword { display: none !important; }";

    private readonly IServerConfigurationManager _config;

    public LoginButton(IServerConfigurationManager config)
    {
        _config = config;
    }

    /// <summary>Eigenes Logo aus Jellyfin Enhanced, sofern dort eines hochgeladen wurde.</summary>
    public string? LogoFile() => BrandingFile("banner-light.png", "icon-transparent.png");

    /// <summary>Favicon aus Jellyfin Enhanced, sonst das von Jellyfin mitgelieferte.</summary>
    public string? FaviconFile() => BrandingFile("favicon.ico") ?? WebFavicon();

    // Die Dateinamen sind fest, der erste vorhandene zählt.
    private string? BrandingFile(params string[] names)
    {
        var dir = Path.Combine(_config.ApplicationPaths.PluginConfigurationsPath, "Jellyfin.Plugin.JellyfinEnhanced", "custom_branding");
        return names
            .Select(name => Path.Combine(dir, name))
            .FirstOrDefault(File.Exists);
    }

    // Jellyfin hängt an den Dateinamen eine Prüfsumme (favicon.<Prüfsumme>.ico).
    private string? WebFavicon()
    {
        var dir = _config.ApplicationPaths.WebPath;
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "favicon*.ico").FirstOrDefault() : null;
    }

    public void Sync(PluginConfiguration cfg)
    {
        var branding = _config.GetConfiguration<BrandingOptions>("branding");
        var parts = new List<string>();
        if (cfg.RegistrationEnabled)
        {
            parts.Add(Button);
        }

        if (cfg.ResetEnabled)
        {
            parts.Add(ResetLink);
        }

        var rules = new List<string>();
        if (cfg.LoginDesign)
        {
            rules.Add(Design(branding.SplashscreenEnabled));
        }

        if (cfg.ResetEnabled)
        {
            rules.Add(HideForgot);
        }

        var block = parts.Count == 0 ? string.Empty : Start + "\n" + string.Join('\n', parts) + "\n" + End;
        var cssBlock = rules.Count == 0 ? string.Empty : CssStart + "\n" + string.Join('\n', rules) + "\n" + CssEnd;
        var disclaimer = Replace(branding.LoginDisclaimer, Start, End, block);
        var css = Replace(branding.CustomCss, CssStart, CssEnd, cssBlock);
        if (disclaimer == (branding.LoginDisclaimer ?? string.Empty) && css == (branding.CustomCss ?? string.Empty))
        {
            return;
        }

        branding.LoginDisclaimer = disclaimer;
        branding.CustomCss = css;
        _config.SaveConfiguration("branding", branding);
    }

    // Adressen relativ zu /web/, damit auch eine Basis-URL funktioniert.
    private string Design(bool splash)
    {
        var variables = new List<string>();
        if (splash)
        {
            variables.Add("--jsu-splash: url(\"../Branding/Splashscreen\");");
        }

        var logo = LogoFile();
        if (logo is not null)
        {
            variables.Add("--jsu-logo-on: \"\";");
            variables.Add("--jsu-logo: url(\"../JellySignup/Logo?v=" + File.GetLastWriteTimeUtc(logo).Ticks + "\");");
        }

        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web.login.css")!;
        using var reader = new StreamReader(stream);
        return ":root { " + string.Join(' ', variables) + " }\n" + reader.ReadToEnd().Trim();
    }

    // Vorhandener Text bleibt erhalten, ersetzt wird nur der eigene Block.
    private static string Replace(string? current, string start, string end, string block)
    {
        var text = current ?? string.Empty;
        var pattern = Regex.Escape(start) + ".*?" + Regex.Escape(end);
        if (block.Length == 0 && !Regex.IsMatch(text, pattern, RegexOptions.Singleline))
        {
            return text;
        }

        var rest = Regex.Replace(text, pattern, string.Empty, RegexOptions.Singleline).TrimEnd();
        return block.Length == 0 ? rest : rest.Length == 0 ? block : rest + "\n\n" + block;
    }
}
