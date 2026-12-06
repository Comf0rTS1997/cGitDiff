using System.IO;
using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Palette;

namespace cGitDiff.Stash;

/// <summary>Registers the Stash feature: the picker, its actions, the toss animation and the palette commands, all per window.</summary>
public static class StashModule
{
    public static IServiceCollection AddStashFeature(this IServiceCollection services)
    {
        services.AddSingleton<IStashTossFaultLog>(_ => new StashTossCrashLogFaults(Path.Combine(AppComposition.DataDirectory, StashTossCrashLogFaults.LogFileName)));
        services.AddScoped<StashToss>();
        services.AddScoped<StashActions>();
        services.AddScoped<StashPickerViewModel>();
        services.AddScoped<IPaletteCommandSource, StashPaletteCommands>();
        return services;
    }
}
