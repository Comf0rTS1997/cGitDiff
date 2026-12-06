using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.RepoSettings;

/// <summary>Registers the RepoSettings feature: the window with its sections, the remote actions and the menu and palette entries, all per window.</summary>
public static class RepoSettingsModule
{
    public static IServiceCollection AddRepoSettingsFeature(this IServiceCollection services)
    {
        services.AddScoped<RepoSettingsWindow>();
        services.AddScoped<RepoSettingsViewModel>();
        services.AddScoped<RepoSettingsBranchesViewModel>();
        services.AddScoped<RepoSettingsRemotesViewModel>();
        services.AddScoped<RepoSettingsIdentityViewModel>();
        services.AddScoped<RepoSettingsLfsViewModel>();
        services.AddScoped<RepoSettingsRemoteActions>();
        services.AddScoped<RepoSettingsUpstreamActions>();
        services.AddScoped<RepoSettingsLauncher>();
        services.AddScoped<IMenuShellContributor, RepoSettingsShellMenuContributor>();
        services.AddScoped<IPaletteCommandSource, RepoSettingsPaletteCommands>();
        return services;
    }
}
