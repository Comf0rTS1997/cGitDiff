using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Blame;

/// <summary>Registers the Blame feature and the File history page that goes with it; the navigator makes the pages, so only their keys are registered.</summary>
public static class BlameModule
{
    public static IServiceCollection AddBlameFeature(this IServiceCollection services)
    {
        services.AddShellPage<BlamePageViewModel>(WorkspacePageKeys.Blame, BlamePageRequest.Parse);
        services.AddShellPage<HistoryFilePageViewModel>(WorkspacePageKeys.FileHistory, HistoryFilePageRequest.Parse);
        services.AddScoped<BlameLauncher>();
        services.AddScoped<BlameFocusedFile>();
        services.AddScoped<IMenuFileContributor, BlameFileMenuContributor>();
        services.AddScoped<IPaletteCommandSource, BlamePaletteCommands>();
        return services;
    }
}
