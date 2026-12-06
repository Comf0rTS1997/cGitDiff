using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.History;

/// <summary>Registers the history services.</summary>
public static class HistoryRegistration
{
    public static IServiceCollection AddHistoryServices(this IServiceCollection services)
    {
        services.AddSingleton<HistoryDetailsReader>();
        services.AddSingleton<HistoryReflogReader>();
        services.AddSingleton<IHistoryLogService, HistoryLogService>();
        services.AddSingleton<IHistoryRemoteLinkService, HistoryRemoteLinkService>();
        services.AddSingleton<IHistoryCommitGraphWriter, HistoryCommitGraphWriter>();
        return services;
    }
}
