using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Commit;

/// <summary>Registers the commit services.</summary>
public static class CommitRegistration
{
    public static IServiceCollection AddCommitServices(this IServiceCollection services)
    {
        services.AddSingleton<ICommitService, CommitService>();
        return services;
    }
}
