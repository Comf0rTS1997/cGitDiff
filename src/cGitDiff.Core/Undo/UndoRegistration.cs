using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Undo;

/// <summary>Registers the undo services.</summary>
public static class UndoRegistration
{
    public static IServiceCollection AddUndoServices(this IServiceCollection services)
    {
        services.AddSingleton<IUndoService, UndoService>();
        return services;
    }
}
