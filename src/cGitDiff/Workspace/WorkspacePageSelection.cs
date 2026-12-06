using cGitDiff.Changes;
using cGitDiff.History;

namespace cGitDiff.Workspace;

/// <summary>A page that can say what is selected on it now, as the request that opens the page on it again.</summary>
public interface IPageSelectionSource
{
    /// <summary>The request for the current selection, or null when nothing is selected.</summary>
    object? SelectionRequest { get; }
}

/// <summary>Reads the selection of a page when it is left, so the navigator saves it with the page's entry and the worktree's state.</summary>
public static class WorkspacePageSelection
{
    public static object? Read(IWorkspacePageViewModel page)
    {
        return page switch
        {
            IPageSelectionSource source => source.SelectionRequest,
            ChangesViewModel changes => changes.Selection.Primary is { } file ? new ChangesPageRequest(file.Path) : null,
            HistoryViewModel history => history.SelectedCommitId() is { IsEmpty: false } id ? new HistoryPageRequest(id, null) : null,
            _ => null,
        };
    }
}
