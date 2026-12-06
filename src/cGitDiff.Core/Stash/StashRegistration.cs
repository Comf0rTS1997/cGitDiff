using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Stash;

/// <summary>Registers the stash services.</summary>
public static class StashRegistration
{
    public static IServiceCollection AddStashServices(this IServiceCollection services)
    {
        services.AddSingleton<IStashService, StashService>();
        services.AddSingleton<IStashAutostashService, StashAutostashService>();
        return services;
    }
}
