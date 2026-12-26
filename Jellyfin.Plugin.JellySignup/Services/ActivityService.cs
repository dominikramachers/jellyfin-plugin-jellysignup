using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Model.Activity;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Einträge im Aktivitätsprotokoll des Dashboards.</summary>
public sealed class ActivityService
{
    private readonly IActivityManager _activity;
    private readonly ILogger<ActivityService> _logger;

    public ActivityService(IActivityManager activity, ILogger<ActivityService> logger)
    {
        _activity = activity;
        _logger = logger;
    }

    public async Task LogAsync(string name)
    {
        try
        {
            await _activity.CreateAsync(new ActivityLog(name, "JellySignup", Guid.Empty)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JellySignup: Aktivitätsprotokoll nicht beschreibbar");
        }
    }
}
