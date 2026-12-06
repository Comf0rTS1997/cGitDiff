using cGitDiff.Core.Git;

namespace cGitDiff.History;

/// <summary>What the Global map needs from the History page that hosts it: the details pane, the view switch and the selection.</summary>
public interface IHistoryGlobalHost
{
    HistoryDetailsViewModel Details { get; }

    bool IsDetailsOpen { get; set; }

    HistoryViewKind ViewKind { get; set; }

    /// <summary>Which commits the Graph list loads: the current branch, or every ref.</summary>
    HistoryScopeKind Scope { get; set; }

    /// <summary>Loads the Graph list again and completes when its first page is ready.</summary>
    Task ReloadAsync();

    /// <summary>The commit selected on the page, or empty.</summary>
    GitObjectId SelectedCommitId();

    /// <summary>Selects a commit in the Graph list, loading more of the log until it is there.</summary>
    Task<bool> GoToCommitAsync(GitObjectId id);

    /// <summary>Loads the Graph list with every ref plus this commit as an extra starting point, then selects it; for a commit only the reflog still keeps.</summary>
    Task<bool> GoToUnreachableCommitAsync(GitObjectId id);
}
