using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Bisect;

/// <summary>Registers the bisect services; the session is per window because each window can bisect its own worktree.</summary>
public static class BisectRegistration
{
    public static IServiceCollection AddBisectServices(this IServiceCollection services)
    {
        services.AddSingleton<BisectStateReader>();
        services.AddSingleton<BisectAutostash>();
        services.AddSingleton<IBisectService, BisectService>();
        services.AddScoped<BisectSession>();
        services.AddScoped<IBisectSession>(provider => provider.GetRequiredService<BisectSession>());
        return services;
    }
}
