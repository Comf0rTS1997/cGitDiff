using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Diff;

/// <summary>Registers the diff services.</summary>
public static class DiffRegistration
{
    public static IServiceCollection AddDiffServices(this IServiceCollection services)
    {
        services.AddSingleton<DiffBlobReader>();
        services.AddSingleton<DiffContentReader>();
        services.AddSingleton<IDiffContentReader>(provider => provider.GetRequiredService<DiffContentReader>());
        services.AddSingleton<DiffExternalTool>();
        services.AddSingleton<IDiffService, DiffService>();
        return services;
    }
}
