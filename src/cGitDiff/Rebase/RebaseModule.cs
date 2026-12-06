using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Palette;

namespace cGitDiff.Rebase;

/// <summary>Registers the Rebase feature: its actions, the commit menu entry and the palette entry, all per window.</summary>
public static class RebaseModule
{
    public static IServiceCollection AddRebaseFeature(this IServiceCollection services)
    {
        services.AddScoped<RebaseActions>();
        services.AddScoped<RebaseContinuation>();
        services.AddScoped<IRebaseContinuation>(provider => provider.GetRequiredService<RebaseContinuation>());
        services.AddScoped<IMenuCommitContributor, RebaseCommitMenuContributor>();
        services.AddScoped<IPaletteCommandSource, RebasePaletteCommands>();
        return services;
    }
}
