using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Welcome;

/// <summary>Registers the Welcome feature; its owner extends this.</summary>
public static class WelcomeModule
{
    public static IServiceCollection AddWelcomeFeature(this IServiceCollection services)
    {
        services.AddSingleton<WelcomeWorktreeCounter>();
        services.AddShellPage<WelcomeViewModel>(WorkspacePageKeys.Welcome);
        return services;
    }
}