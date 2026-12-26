using System.Text.RegularExpressions;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Branding;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Pflegt den Button "Konto erstellen" als markierten Block im Login-Disclaimer.</summary>
public sealed class LoginButton
{
    private const string Start = "<!-- jellysignup:start -->";
    private const string End = "<!-- jellysignup:end -->";

    private const string Block = Start
        + "\n<div style=\"text-align:center;margin-top:1em\"><a href=\"../JellySignup/Signup\" class=\"raised button-submit emby-button\" style=\"display:inline-block;padding:.8em 2em;text-decoration:none\">Konto erstellen</a></div>\n"
        + End;

    private readonly IServerConfigurationManager _config;

    public LoginButton(IServerConfigurationManager config)
    {
        _config = config;
    }

    public void Sync(bool enabled)
    {
        var branding = _config.GetConfiguration<BrandingOptions>("branding");
        var current = branding.LoginDisclaimer ?? string.Empty;
        // Vorhandener Text bleibt erhalten, ersetzt wird nur der eigene Block.
        var rest = Regex.Replace(current, Regex.Escape(Start) + ".*?" + Regex.Escape(End), string.Empty, RegexOptions.Singleline).TrimEnd();
        var next = !enabled ? rest : rest.Length == 0 ? Block : rest + "\n\n" + Block;
        if (next == current)
        {
            return;
        }

        branding.LoginDisclaimer = next;
        _config.SaveConfiguration("branding", branding);
    }
}
