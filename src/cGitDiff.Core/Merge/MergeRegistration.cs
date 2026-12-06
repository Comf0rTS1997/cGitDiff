using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Merge;

/// <summary>Registers the merge services.</summary>
public static class MergeRegistration
{
    public static IServiceCollection AddMergeServices(this IServiceCollection services)
    {
        services.AddSingleton<MergeProbe>();
        services.AddSingleton<MergeOperationRunner>();
        services.AddSingleton<IMergeService, MergeService>();
        return services;
    }
}
