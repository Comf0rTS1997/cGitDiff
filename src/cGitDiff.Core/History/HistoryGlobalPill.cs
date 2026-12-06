namespace cGitDiff.Core.History;

/// <summary>What a pill on the Global map stands for, which decides its colour, glyph and menu.</summary>
public enum HistoryGlobalPillKind
{
    CurrentBranch,
    DetachedHead,
    LocalBranch,
    OtherWorktree,
    RemoteBranch,
    Tag,
    Stash,
    Uncommitted,
    Overflow,
    BisectGood,
    BisectBad,
    BisectSkipped,
    BisectTesting,
    BisectFirstBad,
}

/// <summary>One ref pill of the Global map; RefName is the short ref name for menus and empty for HEAD, stash and overflow pills.</summary>
public sealed record HistoryGlobalPill(HistoryGlobalPillKind Kind, string Text, string RefName, string Tooltip)
{
    /// <summary>The remote branch that sits on the same commit as this local branch, shown as a cloud glyph.</summary>
    public string? SyncedRemote { get; init; }

    public bool HasSyncedRemote => SyncedRemote is not null;

    /// <summary>The stash position for a stash pill, otherwise -1.</summary>
    public int StashIndex { get; init; } = -1;

    /// <summary>True for the pills a bisect puts on commits; they name a state, not a ref.</summary>
    public bool IsBisect => Kind >= HistoryGlobalPillKind.BisectGood;

    public bool HasMenu => RefName.Length > 0 || Kind == HistoryGlobalPillKind.Stash;
}
