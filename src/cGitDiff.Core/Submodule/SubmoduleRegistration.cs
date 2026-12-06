using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Submodule;

/// <summary>Registers the submodule services.</summary>
public static class SubmoduleRegistration
{
    public static IServiceCollection AddSubmoduleServices(this IServiceCollection services)
    {
        services.AddSingleton<ISubmoduleService, SubmoduleService>();
        return services;
    }
}
