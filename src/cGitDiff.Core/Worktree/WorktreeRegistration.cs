using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Worktree;

/// <summary>Registers the worktree services.</summary>
public static class WorktreeRegistration
{
    public static IServiceCollection AddWorktreeServices(this IServiceCollection services)
    {
        services.AddSingleton<IWorktreeService, WorktreeService>();
        return services;
    }
}
