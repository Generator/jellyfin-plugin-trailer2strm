using Jellyfin.Plugin.Trailer2Strm.Configuration;
using Jellyfin.Plugin.Trailer2Strm.HostedServices;
using Jellyfin.Plugin.Trailer2Strm.Services;
using Jellyfin.Plugin.Trailer2Strm.Tasks;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Plugin.Trailer2Strm;

/// <summary>
/// Registers plugin services with the DI container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, MediaBrowser.Controller.IServerApplicationHost applicationHost)
    {
        // Use the plugin instance's configuration (loaded from disk with user settings).
        // Resolve at runtime to avoid stale config after save — Jellyfin replaces the
        // Configuration instance on save.
        serviceCollection.AddScoped<PluginConfiguration>(sp =>
        {
            var config = Trailer2StrmPlugin.Instance?.Configuration;
            if (config == null)
            {
                config = new PluginConfiguration();
            }

            return config;
        });

        // Register IMDb API client
        serviceCollection.AddSingleton<ImdbClient>();

        // Register core services (stateless — safe as singletons so the hosted
        // service can consume them without a scoped-in-singleton mismatch)
        serviceCollection.AddSingleton<TrailerFilter>();
        serviceCollection.AddSingleton<StrmWriter>();
        serviceCollection.AddSingleton<TrailerScanService>();

        // Register the scheduled task (Jellyfin auto-discovers IScheduledTask via DI)
        serviceCollection.AddSingleton<TrailerScanTask>();

        // Register the library change handler (item added/updated events)
        serviceCollection.AddHostedService<LibraryChangeHandler>();

        // Register the post-scan task (runs after every full library scan/refresh)
        serviceCollection.AddSingleton<ILibraryPostScanTask, Trailer2StrmPostScanTask>();
    }
}