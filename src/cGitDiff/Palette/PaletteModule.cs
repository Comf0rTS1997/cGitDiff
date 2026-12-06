using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Palette;

/// <summary>Registers the Palette feature; everything is per window because the sources and the focused worktree are.</summary>
public static class PaletteModule
{
    public static IServiceCollection AddPaletteFeature(this IServiceCollection services)
    {
        services.AddScoped<PaletteCommandRegistry>();
        services.AddScoped<IPaletteLauncher, PaletteLauncher>();
        services.AddScoped<PaletteGoToIndex>();
        services.AddScoped<PaletteViewModel>();
        services.AddScoped<PaletteSearchHotkey>();
        services.AddScoped<IPaletteCommandSource, PaletteOwnCommands>();
        services.AddScoped<PaletteMenuChooser>();
        services.AddScoped<IPaletteCommandSource, PaletteOperationCommands>();
        return services;
    }
}
