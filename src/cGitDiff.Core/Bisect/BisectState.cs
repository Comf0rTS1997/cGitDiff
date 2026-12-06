using cGitDiff.Core.Git;
using cGitDiff.Core.History;

namespace cGitDiff.Core.Bisect;

/// <summary>Everything a running bisect knows, read from the repository in one go and never changed afterwards.</summary>
public sealed record BisectState(
    BisectTerms Terms,
    GitObjectId Bad,
    IReadOnlySet<GitObjectId> Goods,
    IReadOnlySet<GitObjectId> Skips,
    GitObjectId LastGood,
    IReadOnlySet<GitObjectId> Candidates,
    BisectPhase Phase,
    GitObjectId Test,
    int Left,
    int Right,
    int StepsLeft,
    IReadOnlyList<GitObjectId> Possible,
    string? StartedFrom,
    IReadOnlyDictionary<GitObjectId, HistoryCommitHeader> Headers)
{
    /// <summary>The commit the bisect found, or empty while it is still looking.</summary>
    public GitObjectId FirstBad => Phase == BisectPhase.FirstBadFound ? Bad : GitObjectId.Empty;

    /// <summary>The commit the strip and bars talk about: the one under test, else the bad one.</summary>
    public GitObjectId Focus => Phase == BisectPhase.Testing ? Test : Bad;

    public bool IsTesting => Phase == BisectPhase.Testing;

    /// <summary>True for a commit still in play that a verdict can narrow, which is every candidate except the bad one.</summary>
    public bool CanMark(GitObjectId id)
    {
        return IsTesting && id != Bad && Candidates.Contains(id);
    }

    public HistoryCommitHeader? HeaderOf(GitObjectId id)
    {
        return Headers.GetValueOrDefault(id);
    }

    public BisectMark MarkOf(GitObjectId id)
    {
        if (id == Bad)
        {
            return Phase == BisectPhase.FirstBadFound ? BisectMark.FirstBad : BisectMark.Bad;
        }

        if (Phase == BisectPhase.Testing && id == Test)
        {
            return BisectMark.Testing;
        }

        if (Goods.Contains(id))
        {
            return BisectMark.Good;
        }

        return Skips.Contains(id) ? BisectMark.Skipped : BisectMark.None;
    }

    /// <summary>True when nothing a viewer could show differs, so an unchanged re-read can be dropped.</summary>
    public bool IsSameAs(BisectState? other)
    {
        return other is not null
            && Bad == other.Bad
            && Phase == other.Phase
            && Test == other.Test
            && LastGood == other.LastGood
            && Candidates.Count == other.Candidates.Count
            && Goods.SetEquals(other.Goods)
            && Skips.SetEquals(other.Skips);
    }
}
