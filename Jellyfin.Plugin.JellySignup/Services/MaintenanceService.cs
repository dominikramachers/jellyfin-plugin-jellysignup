using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

public sealed class MaintenanceService : BackgroundService
{
    private readonly LoginButton _button;
    private readonly SignupStore _store;
    private readonly ILogger<MaintenanceService> _logger;

    public MaintenanceService(LoginButton button, SignupStore store, ILogger<MaintenanceService> logger)
    {
        _button = button;
        _store = store;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken).ConfigureAwait(false);
            _store.Recover();
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var cfg = Plugin.Instance?.Configuration;
                    if (cfg is not null)
                    {
                        _button.Sync(cfg);
                    }

                    _store.Purge();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "JellySignup: Wartung fehlgeschlagen");
                }

                await Task.Delay(TimeSpan.FromHours(1), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Server wird beendet.
        }
    }
}
