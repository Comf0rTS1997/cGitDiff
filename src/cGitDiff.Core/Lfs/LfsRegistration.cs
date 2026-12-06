using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace cGitDiff.Core.Lfs;

/// <summary>Registers the LFS services.</summary>
public static class LfsRegistration
{
    public static IServiceCollection AddLfsServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILfsLockReader, LfsLockReader>();
        services.AddSingleton<LfsLockCache>();
        services.AddSingleton<LfsStatusReader>();
        services.AddSingleton<LfsAttributesReader>();
        services.AddSingleton<LfsMarkMemory>();
        services.AddSingleton<LfsUsageProbe>();
        services.AddSingleton<LfsMarkProvider>();
        services.AddSingleton<ILfsMarkProvider>(provider => provider.GetRequiredService<LfsMarkProvider>());
        services.AddSingleton<ILfsMarkLookup>(provider => provider.GetRequiredService<LfsMarkMemory>());
        services.AddSingleton<ILfsService, LfsService>();
        return services;
    }
}
