using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>
/// Trägt über das Plugin File Transformation (per Reflection, wie beim Zahlungsstatus) das Skript für das
/// Zahl-Badge in die index.html ein. Ohne File Transformation fehlt nur das Badge.
/// </summary>
public sealed class ClientScriptRegistration : BackgroundService
{
    private readonly ILogger<ClientScriptRegistration> _logger;

    public ClientScriptRegistration(ILogger<ClientScriptRegistration> logger)
    {
        _logger = logger;
    }

    /// <summary>Wird von File Transformation aufgerufen: fügt das Skript vor &lt;/body&gt; ein.</summary>
    public static string TransformIndexHtml(object payload)
    {
        var text = payload?.ToString() ?? throw new InvalidOperationException("Kein Inhalt von File Transformation.");
        if (text.TrimStart().StartsWith('{'))
        {
            using var doc = JsonDocument.Parse(text);
            text = doc.RootElement.GetProperty("contents").GetString() ?? string.Empty;
        }

        // Alles, was keine ganze HTML-Seite ist, bleibt unverändert.
        var idx = text.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (idx < 0 || !text.Contains("<html", StringComparison.OrdinalIgnoreCase)
            || text.Contains("JellySignup/client.js", StringComparison.Ordinal))
        {
            return text;
        }

        var version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0";
        return text.Insert(idx, "<script src=\"../JellySignup/client.js?v=" + version + "\" defer></script>");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Mehrere Versuche, falls File Transformation erst kurz nach dem Start bereit ist.
        foreach (var delay in new[] { 0, 10, 30, 60 })
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (TryRegister())
            {
                return;
            }
        }
    }

    private bool TryRegister()
    {
        try
        {
            var asm = AssemblyLoadContext.All.SelectMany(c => c.Assemblies)
                .FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) ?? false);
            var method = asm?.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface")?.GetMethod("RegisterTransformation");
            if (method is null)
            {
                _logger.LogInformation("JellySignup: File Transformation nicht gefunden, kein Zahl-Badge im Web-Client");
                return asm is null;
            }

            var json = JsonSerializer.Serialize(new
            {
                id = Plugin.PluginGuid,
                // Genau dieser Schlüssel, wie beim Zahlungsstatus: File Transformation führt je Datei nur die
                // Einträge EINES Musters aus. Ein abweichendes Muster ginge dann leer aus.
                fileNamePattern = "index.html",
                callbackAssembly = typeof(ClientScriptRegistration).Assembly.FullName,
                callbackClass = typeof(ClientScriptRegistration).FullName,
                callbackMethod = nameof(TransformIndexHtml)
            });

            // Erwartet ein JObject (Newtonsoft). Ohne eigene Referenz über Parse des Parametertyps bauen.
            var type = method.GetParameters()[0].ParameterType;
            var parse = type == typeof(string) ? null : type.GetMethod("Parse", new[] { typeof(string) });
            var arg = parse is null ? json : parse.Invoke(null, new object[] { json });
            method.Invoke(null, new[] { arg });
            _logger.LogInformation("JellySignup: Skript bei File Transformation registriert");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning((ex as TargetInvocationException)?.InnerException ?? ex, "JellySignup: Registrierung bei File Transformation fehlgeschlagen");
            return false;
        }
    }
}
