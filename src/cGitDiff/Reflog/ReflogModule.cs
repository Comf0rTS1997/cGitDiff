using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;

namespace cGitDiff.Reflog;

/// <summary>Registers the Reflog feature: undo, the reflog window and their menu and palette entries.</summary>
public static class ReflogModule
{
    public static IServiceCollection AddReflogFeature(this IServiceCollection services)
    {
        services.AddScoped<ReflogUndoActions>();
        services.AddScoped<IOperationUndo>(provider => provider.GetRequiredService<ReflogUndoActions>());
        services.AddScoped<ReflogActions>();
        services.AddTransient<ReflogViewModel>();
        services.AddTransient<ReflogWindow>();
        services.AddScoped<IPaletteCommandSource, ReflogPaletteCommands>();
        services.AddScoped<IMenuShellContributor, ReflogShellMenuContributor>();
        return services;
    }
}
