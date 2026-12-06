using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Staging;

/// <summary>Registers the staging services.</summary>
public static class StagingRegistration
{
    public static IServiceCollection AddStagingServices(this IServiceCollection services)
    {
        services.AddSingleton<IStagingService, StagingService>();
        return services;
    }
}
