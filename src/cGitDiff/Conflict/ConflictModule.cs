using cGitDiff.Palette;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Conflict;

/// <summary>Registers the Conflict feature: its page and the palette entry that opens it.</summary>
public static class ConflictModule
{
    public static IServiceCollection AddConflictFeature(this IServiceCollection services)
    {
        services.AddShellPage<ConflictViewModel>(WorkspacePageKeys.Conflict);
        services.AddScoped<IPaletteCommandSource, ConflictPaletteCommands>();
        return services;
    }
}
