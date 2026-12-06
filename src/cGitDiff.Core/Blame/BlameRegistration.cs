using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Core.FileHistory;

namespace cGitDiff.Core.Blame;

/// <summary>Registers the blame service.</summary>
public static class BlameRegistration
{
    public static IServiceCollection AddBlameServices(this IServiceCollection services)
    {
        services.AddSingleton<IBlameService, BlameService>();
        return services;
    }
}
