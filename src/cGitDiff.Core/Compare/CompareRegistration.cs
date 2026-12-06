using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Compare;

/// <summary>Registers the compare services.</summary>
public static class CompareRegistration
{
    public static IServiceCollection AddCompareServices(this IServiceCollection services)
    {
        services.AddSingleton<ICompareService, CompareService>();
        return services;
    }
}
