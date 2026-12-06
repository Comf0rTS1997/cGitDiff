using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Sync;

/// <summary>Registers the sync services.</summary>
public static class SyncRegistration
{
    public static IServiceCollection AddSyncServices(this IServiceCollection services)
    {
        services.AddSingleton<ISyncService, SyncService>();
        return services;
    }
}
