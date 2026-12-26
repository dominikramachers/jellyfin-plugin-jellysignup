using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.JellySignup;

/// <summary>Plugin-Einstiegspunkt.</summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public const string PluginGuid = "b3e1d9c4-6a2f-4c7b-9d58-2f1a7e0c4b91";

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "JellySignup";

    public override Guid Id => Guid.Parse(PluginGuid);

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "JellySignup",
            DisplayName = "Registrierung",
            EmbeddedResourcePath = GetType().Namespace + ".Web.admin.html",
            EnableInMainMenu = true,
            MenuSection = "server",
            MenuIcon = "person_add"
        };
    }
}
