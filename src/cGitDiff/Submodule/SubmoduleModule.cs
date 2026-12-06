using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Submodule;

/// <summary>Registers the Submodule feature: the catalog, the actions and the menu and palette entries, all per window.</summary>
public static class SubmoduleModule
{
    public static IServiceCollection AddSubmoduleFeature(this IServiceCollection services)
    {
        services.AddScoped<SubmoduleCatalog>();
        services.AddScoped<SubmoduleActions>();
        services.AddScoped<IMenuShellContributor, SubmoduleShellMenuContributor>();
        services.AddScoped<IPaletteCommandSource, SubmodulePaletteCommands>();
        return services;
    }
}
