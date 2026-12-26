using Jellyfin.Plugin.JellySignup.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellySignup;

public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<SignupStore>();
        serviceCollection.AddSingleton<SecretStore>();
        serviceCollection.AddSingleton<RateLimiter>();
        serviceCollection.AddSingleton<MailService>();
        serviceCollection.AddSingleton<SeerrClient>();
        serviceCollection.AddSingleton<LoginButton>();
        serviceCollection.AddSingleton<HashTestService>();
        serviceCollection.AddSingleton<ActivityService>();
        serviceCollection.AddSingleton<ApprovalService>();
        serviceCollection.AddSingleton<PasswordResetService>();
        serviceCollection.AddSingleton<NotificationService>();
        serviceCollection.AddHostedService(p => p.GetRequiredService<NotificationService>());
        serviceCollection.AddHostedService<MaintenanceService>();
        serviceCollection.AddHostedService<ClientScriptRegistration>();
    }
}
