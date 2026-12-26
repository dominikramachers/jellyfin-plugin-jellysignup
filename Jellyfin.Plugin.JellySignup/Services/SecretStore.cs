using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.JellySignup.Services;

public sealed class Secrets
{
    public string SmtpPassword { get; set; } = string.Empty;
    public string SeerrApiKey { get; set; } = string.Empty;
    public string WebhookUrl { get; set; } = string.Empty;
}

public sealed class SecretStore
{
    private readonly object _lock = new();
    private readonly string _path;

    public SecretStore(IApplicationPaths paths)
    {
        var dir = Path.Combine(paths.DataPath, "jellysignup");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "secrets.json");
    }

    public Secrets Get()
    {
        lock (_lock)
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<Secrets>(File.ReadAllText(_path)) ?? new Secrets()
                : new Secrets();
        }
    }

    public void Update(Action<Secrets> change)
    {
        lock (_lock)
        {
            var s = Get();
            change(s);
            SafeFile.Write(_path, JsonSerializer.Serialize(s));
        }
    }
}
