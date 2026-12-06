using System.ComponentModel;
using cGitDiff.Conflict;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Conflict;

/// <summary>A navigator that makes the real Conflict page view model when it is sent to the Conflict page, and records where it was sent.</summary>
public sealed class ConflictPageNavigator : IWorkspaceNavigator
{
    private readonly Func<Task<ConflictViewModel>> createPage;

    public ConflictPageNavigator(Func<Task<ConflictViewModel>> createPage)
    {
        this.createPage = createPage;
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public List<(WorkspacePageKey Key, object? Parameter)> Visits { get; } = [];

    public ConflictViewModel? Page { get; private set; }

    public WorkspacePageKey? CurrentKey => Page is null ? null : WorkspacePageKeys.Conflict;

    public IWorkspacePageViewModel? CurrentPage => Page;

    public bool CanGoBack => false;

    public bool CanGoForward => false;

    /// <summary>Shows the page without recording a visit, as when the user was already on it.</summary>
    public async Task<ConflictViewModel> OpenAsync()
    {
        Page = await createPage();
        return Page;
    }

    public async Task NavigateAsync(WorkspacePageKey key, object? parameter)
    {
        Visits.Add((key, parameter));

        if (key == WorkspacePageKeys.Conflict)
        {
            await OpenAsync();
        }
    }

    public Task GoBackAsync() => Task.CompletedTask;

    public Task GoForwardAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;
}
