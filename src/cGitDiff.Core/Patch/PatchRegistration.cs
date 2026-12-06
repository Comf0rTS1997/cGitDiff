using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Patch;

/// <summary>Registers the patch services.</summary>
public static class PatchRegistration
{
    public static IServiceCollection AddPatchServices(this IServiceCollection services)
    {
        services.AddSingleton<IPatchService, PatchService>();
        return services;
    }
}
