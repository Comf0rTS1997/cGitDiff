using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Worktree;

/// <summary>Registers the Worktree feature: the picker, its actions and monitor, and the menu and palette contributions, all per window.</summary>
public static class WorktreeModule
{
    public static IServiceCollection AddWorktreeFeature(this IServiceCollection services)
    {
        services.AddSingleton<WorktreeFocusBroker>();
        services.AddScoped<WorktreeActivityMonitor>();
        services.AddScoped<WorktreeActions>();
        services.AddScoped<WorktreePickerViewModel>();
        services.AddScoped<IMenuRefContributor, WorktreeRefMenuContributor>();
        services.AddScoped<IMenuCommitContributor, WorktreeCommitMenuContributor>();
        services.AddScoped<IPaletteCommandSource, WorktreePaletteCommands>();
        return services;
    }
}
