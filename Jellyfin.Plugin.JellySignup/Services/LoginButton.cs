using System.Text.RegularExpressions;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Branding;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Pflegt die markierten Blöcke im Login-Disclaimer (Button, Link) und im eigenen CSS.</summary>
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
    private const string CssBlock = CssStart + "\n#loginPage .btnForgotPassword { display: none !important; }\n" + CssEnd;

    private readonly IServerConfigurationManager _config;

    public LoginButton(IServerConfigurationManager config)
    {
        _config = config;
    }

    public void Sync(bool signup, bool reset)
    {
        var branding = _config.GetConfiguration<BrandingOptions>("branding");
        var parts = new List<string>();
        if (signup)
        {
            parts.Add(Button);
        }

        if (reset)
        {
            parts.Add(ResetLink);
        }

        var block = parts.Count == 0 ? string.Empty : Start + "\n" + string.Join('\n', parts) + "\n" + End;
        var disclaimer = Replace(branding.LoginDisclaimer, Start, End, block);
        var css = Replace(branding.CustomCss, CssStart, CssEnd, reset ? CssBlock : string.Empty);
        if (disclaimer == (branding.LoginDisclaimer ?? string.Empty) && css == (branding.CustomCss ?? string.Empty))
        {
            return;
        }

        branding.LoginDisclaimer = disclaimer;
        branding.CustomCss = css;
        _config.SaveConfiguration("branding", branding);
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
