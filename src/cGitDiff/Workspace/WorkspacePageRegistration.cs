using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Workspace;

/// <summary>Tells the navigator which view model class shows a page key; the view comes from a data template in the feature's resources.</summary>
public sealed record WorkspacePageRegistration(WorkspacePageKey Key, Type ViewModelType)
{
    /// <summary>Turns the saved text of a parameter back into the page's request; null for text that no longer parses.</summary>
    public Func<string, object?>? ParseParameter { get; init; }
}

public static class WorkspacePageRegistrationExtensions
{
    /// <summary>Registers the page in a feature module; the navigator creates the view model with its dependencies from the window scope.</summary>
    public static IServiceCollection AddShellPage<TViewModel>(this IServiceCollection services, WorkspacePageKey key)
        where TViewModel : class, IWorkspacePageViewModel
    {
        services.AddSingleton(new WorkspacePageRegistration(key, typeof(TViewModel)));
        return services;
    }

    /// <summary>As above, for a page whose request has a text form that survives a restart.</summary>
    public static IServiceCollection AddShellPage<TViewModel>(this IServiceCollection services, WorkspacePageKey key, Func<string, object?> parseParameter)
        where TViewModel : class, IWorkspacePageViewModel
    {
        services.AddSingleton(new WorkspacePageRegistration(key, typeof(TViewModel)) { ParseParameter = parseParameter });
        return services;
    }
}
