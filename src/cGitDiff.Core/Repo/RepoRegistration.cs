using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Repo;

/// <summary>Registers the shared repository readers.</summary>
public static class RepoRegistration
{
    public static IServiceCollection AddRepoServices(this IServiceCollection services)
    {
        services.AddSingleton<RepoLocator>();
        services.AddSingleton<RepoStateReader>();
        services.AddSingleton<RepoOperationReader>();
        services.AddSingleton<IRepoWatcherFactory, RepoWatcherFactory>();
        services.AddSingleton<IRepoRefService, RepoRefService>();
        services.AddSingleton<IRepoDefaultBranchService, RepoDefaultBranchService>();
        services.AddSingleton<IRepoWorktreeReader, RepoWorktreeReader>();
        return services;
    }
}
