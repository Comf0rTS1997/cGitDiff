using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.History;

/// <summary>Registers the services of the Global map.</summary>
public static class HistoryGlobalRegistration
{
    public static IServiceCollection AddHistoryGlobalServices(this IServiceCollection services)
    {
        services.AddSingleton<HistoryGlobalLoader>();
        return services;
    }
}
