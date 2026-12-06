using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.History;

/// <summary>Registers the History feature: the page, its helpers and the tag menu and palette contributions.</summary>
public static class HistoryModule
{
    public static IServiceCollection AddHistoryFeature(this IServiceCollection services)
    {
        services.AddShellPage<HistoryViewModel>(WorkspacePageKeys.History);
        services.AddSingleton<HistoryRepoInfoLoader>();
        services.AddScoped<HistoryCommitActions>();
        services.AddScoped<HistoryCommitMenu>();
        services.AddTransient<HistoryDetailsViewModel>();
        services.AddTransient<HistoryCommitWindow>();
        services.AddScoped<IMenuRefContributor, HistoryTagMenuContributor>();
        services.AddScoped<IPaletteCommandSource, HistoryPaletteSource>();
        services.AddHistoryGlobalFeature();
        return services;
    }
}
