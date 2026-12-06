using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Palette;

namespace cGitDiff.Shell;

/// <summary>Registers the Shell feature: the window, its view models and the shell's own palette commands, all per window.</summary>
public static class ShellModule
{
    public static IServiceCollection AddShellFeature(this IServiceCollection services)
    {
        services.AddScoped<ShellWindow>();
        services.AddScoped<ShellViewModel>();
        services.AddScoped<ShellCommandBarViewModel>();
        services.AddScoped<ShellStateBarViewModel>();
        services.AddScoped<ShellStatusBarViewModel>();
        services.AddScoped<ShellGitLogViewModel>();
        services.AddScoped<ShellSyncViewModel>();
        services.AddScoped<ShellAutoFetch>();
        services.AddScoped<ShellRepositoryCommands>();
        services.AddScoped<IShellRepoMonitor, ShellRepoMonitor>();
        services.AddScoped<IShellStateBarSource, ShellRepoStateBarSource>();
        services.AddScoped<IPaletteCommandSource, ShellPaletteCommands>();
        return services;
    }
}
