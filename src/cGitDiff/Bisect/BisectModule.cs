using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Shell;

namespace cGitDiff.Bisect;

/// <summary>Registers the Bisect feature: the controller and everything it contributes to the shell, all per window.</summary>
public static class BisectModule
{
    public static IServiceCollection AddBisectFeature(this IServiceCollection services)
    {
        services.AddScoped<BisectController>();
        services.AddScoped<IShellStatusModeStrip, BisectStatusStrip>();
        services.AddScoped<IShellStateBarSource, BisectStateBarSource>();
        services.AddScoped<IMenuCommitContributor, BisectCommitMenuContributor>();
        services.AddScoped<IPaletteCommandSource, BisectPaletteSource>();
        return services;
    }
}
