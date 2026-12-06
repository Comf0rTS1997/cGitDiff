namespace cGitDiff.History;

/// <summary>Settings of the History page; the view chosen per worktree lives in view state.</summary>
public sealed record HistorySettings
{
    public HistoryViewKind DefaultView { get; init; } = HistoryViewKind.Global;

    public HistoryScopeKind Scope { get; init; } = HistoryScopeKind.CurrentBranch;

    /// <summary>Writes git's commit-graph file after the first page when the repository has none, so later opens are fast.</summary>
    public bool WriteCommitGraph { get; init; } = true;
}

/// <summary>The two ways to look at history.</summary>
public enum HistoryViewKind
{
    Global,
    Graph,
}

/// <summary>Which commits the Graph view lists.</summary>
public enum HistoryScopeKind
{
    CurrentBranch,
    AllRefs,
}
