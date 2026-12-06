using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Status;

/// <summary>Registers the status services.</summary>
public static class StatusRegistration
{
    public static IServiceCollection AddStatusServices(this IServiceCollection services)
    {
        services.AddSingleton<StatusService>();
        services.AddSingleton<IStatusService>(provider => provider.GetRequiredService<StatusService>());
        services.AddSingleton<IStatusWorktreeCounter>(provider => provider.GetRequiredService<StatusService>());
        return services;
    }
}
