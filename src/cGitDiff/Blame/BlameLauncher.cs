using cGitDiff.Core.Git;
using cGitDiff.History;
using cGitDiff.Workspace;

namespace cGitDiff.Blame;

/// <summary>The one place that opens the blame and file history pages, so menus, palette and the pages themselves navigate alike.</summary>
public sealed class BlameLauncher
{
    private readonly IWorkspaceNavigator navigator;

    public BlameLauncher(IWorkspaceNavigator navigator)
    {
        this.navigator = navigator;
    }

    /// <summary>Opens the blame of a file; a null revision blames the working copy.</summary>
    public Task OpenBlameAsync(string path, string? revision, int? line)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Blame, new BlamePageRequest(path, revision, line));
    }

    /// <summary>Opens the history of a file, starting at the revision or at HEAD.</summary>
    public Task OpenFileHistoryAsync(string path, string? revision)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.FileHistory, new HistoryFilePageRequest(path, revision));
    }

    /// <summary>Shows a commit in the History page.</summary>
    public Task OpenCommitAsync(GitObjectId id)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.History, new HistoryPageRequest(id, null));
    }
}
