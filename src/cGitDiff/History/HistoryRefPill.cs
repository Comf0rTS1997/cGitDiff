using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;

namespace cGitDiff.History;

/// <summary>What a ref pill stands for, which decides its colour, icon and menu.</summary>
public enum HistoryRefPillKind
{
    CurrentBranch,
    DetachedHead,
    LocalBranch,
    RemoteBranch,
    Tag,
    OtherWorktree,
    BisectGood,
    BisectBad,
    BisectSkipped,
    BisectTesting,
    BisectFirstBad,
}

/// <summary>One pill before a commit message; RefName is the short ref name for menus, empty for HEAD and bisect pills.</summary>
public sealed record HistoryRefPill(HistoryRefPillKind Kind, string Text, string RefName, string Tooltip, GitObjectId CommitId)
{
    /// <summary>The name of the remote branch on the same commit as this local branch, shown as a cloud glyph.</summary>
    public string? SyncedRemote { get; init; }

    public bool HasSyncedRemote => SyncedRemote is not null;

    public bool IsBisect => Kind >= HistoryRefPillKind.BisectGood;

    public bool HasMenu => RefName.Length > 0 && Kind is HistoryRefPillKind.CurrentBranch or HistoryRefPillKind.LocalBranch or HistoryRefPillKind.RemoteBranch or HistoryRefPillKind.Tag or HistoryRefPillKind.OtherWorktree;

    public static HistoryRefPillKind KindOf(BisectMark mark)
    {
        return mark switch
        {
            BisectMark.Good => HistoryRefPillKind.BisectGood,
            BisectMark.Bad => HistoryRefPillKind.BisectBad,
            BisectMark.Skipped => HistoryRefPillKind.BisectSkipped,
            BisectMark.Testing => HistoryRefPillKind.BisectTesting,
            BisectMark.FirstBad => HistoryRefPillKind.BisectFirstBad,
            _ => throw new ArgumentOutOfRangeException(nameof(mark), mark, "This mark has no pill."),
        };
    }
}
