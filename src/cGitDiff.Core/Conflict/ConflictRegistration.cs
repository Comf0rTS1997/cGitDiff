using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Conflict;

/// <summary>Registers the conflict services.</summary>
public static class ConflictRegistration
{
    public static IServiceCollection AddConflictServices(this IServiceCollection services)
    {
        services.AddSingleton<IConflictService, ConflictService>();
        return services;
    }
}
