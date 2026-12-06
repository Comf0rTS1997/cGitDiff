using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Branch;

/// <summary>Registers the Branch feature: the picker, its actions and the menu and palette contributions, all per window.</summary>
public static class BranchModule
{
    public static IServiceCollection AddBranchFeature(this IServiceCollection services)
    {
        services.AddScoped<BranchActions>();
        services.AddScoped<BranchPickerViewModel>();
        services.AddScoped<IMenuRefContributor, BranchRefMenuContributor>();
        services.AddScoped<IMenuCommitContributor, BranchCommitMenuContributor>();
        services.AddScoped<IPaletteCommandSource, BranchPaletteCommands>();
        return services;
    }
}
