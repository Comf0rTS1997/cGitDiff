using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Palette;

namespace cGitDiff.Diff;

/// <summary>Registers the Diff feature; hosts get a new DiffViewModel for each diff they show.</summary>
public static class DiffModule
{
    public static IServiceCollection AddDiffFeature(this IServiceCollection services)
    {
        services.AddScoped<DiffFileActions>();
        services.AddScoped<DiffActiveView>();
        services.AddScoped<IPaletteCommandSource, DiffPaletteCommands>();
        services.AddTransient<DiffViewModel>();
        return services;
    }
}
