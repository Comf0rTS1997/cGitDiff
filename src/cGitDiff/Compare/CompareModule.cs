using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Compare;

/// <summary>Registers the Compare feature: the window, its launcher and the commit, ref and palette contributions that open it.</summary>
public static class CompareModule
{
    public static IServiceCollection AddCompareFeature(this IServiceCollection services)
    {
        services.AddTransient<CompareViewModel>();
        services.AddTransient<CompareWindow>();
        services.AddSingleton<CompareWindowRegistry>();
        services.AddScoped<CompareLauncher>();
        services.AddScoped<IMenuCommitContributor, CompareCommitMenuContributor>();
        services.AddScoped<IMenuRefContributor, CompareRefMenuContributor>();
        services.AddScoped<IPaletteCommandSource, ComparePaletteCommands>();
        return services;
    }
}
