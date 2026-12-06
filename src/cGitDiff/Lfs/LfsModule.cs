using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Lfs;

/// <summary>Registers the Lfs feature: its actions, the file menu entries and the palette commands, all per window.</summary>
public static class LfsModule
{
    public static IServiceCollection AddLfsFeature(this IServiceCollection services)
    {
        services.AddScoped<LfsActions>();
        services.AddScoped<LfsWorkspaceSync>();
        services.AddScoped<IMenuFileContributor, LfsFileMenuContributor>();
        services.AddScoped<IPaletteCommandSource, LfsPaletteCommands>();
        return services;
    }
}
