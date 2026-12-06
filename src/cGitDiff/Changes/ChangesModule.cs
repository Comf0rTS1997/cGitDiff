using cGitDiff.Palette;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Changes;

/// <summary>Registers the Changes feature: the page, its per-window services and the palette commands.</summary>
public static class ChangesModule
{
    public static IServiceCollection AddChangesFeature(this IServiceCollection services)
    {
        services.AddShellPage<ChangesViewModel>(WorkspacePageKeys.Changes);
        services.AddScoped<ChangesStateStore>();
        services.AddScoped<ChangesOperations>();
        services.AddScoped<ChangesMenuFactory>();
        services.AddScoped<ChangesCommandHub>();
        services.AddScoped<ChangesLauncher>();
        services.AddScoped<ChangesCommitUndo>();
        services.AddScoped<ChangesDiffRequests>();
        services.AddTransient<ChangesDiffHost>();
        services.AddTransient<ChangesCommitViewModel>();
        services.AddTransient<ChangesSlide>();
        services.AddScoped<IPaletteCommandSource, ChangesPaletteCommands>();
        return services;
    }
}
