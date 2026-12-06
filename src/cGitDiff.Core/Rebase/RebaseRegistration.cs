using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Rebase;

/// <summary>Registers the rebase services.</summary>
public static class RebaseRegistration
{
    public static IServiceCollection AddRebaseServices(this IServiceCollection services)
    {
        services.AddSingleton(_ => RebaseEditorOptions.ForExecutable(Environment.ProcessPath ?? throw new InvalidOperationException("The path of the running program is not known.")));
        services.AddSingleton<IRebaseTodoService, RebaseTodoService>();
        services.AddSingleton<IRebaseInteractiveService, RebaseInteractiveService>();
        return services;
    }
}
