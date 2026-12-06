using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Branch;

/// <summary>Registers the branch services.</summary>
public static class BranchRegistration
{
    public static IServiceCollection AddBranchServices(this IServiceCollection services)
    {
        services.AddSingleton<IBranchService, BranchService>();
        return services;
    }
}
