namespace cGitDiff.Workspace;

/// <summary>The view model of a page the navigator shows; the navigator makes a new one for each visit and disposes it when the page is left.</summary>
public interface IWorkspacePageViewModel
{
    /// <summary>Loads the page; the token is cancelled when the user leaves the page before it finished.</summary>
    Task ActivateAsync(object? parameter, CancellationToken cancellationToken);

    /// <summary>Called when the page is left; stop watchers and in-flight work here.</summary>
    void Deactivate();
}
