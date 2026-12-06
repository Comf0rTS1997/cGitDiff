using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Git;

/// <summary>Registers the git backend.</summary>
public static class GitRegistration
{
    public static IServiceCollection AddGitServices(this IServiceCollection services)
    {
        services.AddSingleton<GitEnvironment>();
        services.AddSingleton<GitCommandLog>();
        services.AddSingleton<GitRunner>();
        services.AddSingleton<IGitClientFactory, GitClientFactory>();
        return services;
    }
}
