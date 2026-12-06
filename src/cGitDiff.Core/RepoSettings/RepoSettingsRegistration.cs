using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.RepoSettings;

/// <summary>Registers the repository settings services.</summary>
public static class RepoSettingsRegistration
{
    public static IServiceCollection AddRepoSettingsServices(this IServiceCollection services)
    {
        services.AddSingleton<IRepoSettingsConfigService, RepoSettingsConfigService>();
        services.AddSingleton<IRepoSettingsRemoteService, RepoSettingsRemoteService>();
        return services;
    }
}
