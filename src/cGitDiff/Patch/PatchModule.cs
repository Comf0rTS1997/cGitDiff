using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Patch;

/// <summary>Registers the Patch feature: the apply actions and their menu and palette entries, all per window.</summary>
public static class PatchModule
{
    public static IServiceCollection AddPatchFeature(this IServiceCollection services)
    {
        services.AddScoped<PatchActions>();
        services.AddScoped<IMenuShellContributor, PatchShellMenuContributor>();
        services.AddScoped<IPaletteCommandSource, PatchPaletteCommands>();
        return services;
    }
}
