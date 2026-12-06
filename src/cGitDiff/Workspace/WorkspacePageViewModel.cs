using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Workspace;

/// <summary>A convenient base for page view models that load nothing or override only what they need.</summary>
public abstract class WorkspacePageViewModel : ObservableObject, IWorkspacePageViewModel
{
    public virtual Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public virtual void Deactivate()
    {
    }
}
