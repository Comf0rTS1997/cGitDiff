using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.History;

/// <summary>Everything the Global map needs to know about the refs: which commits are tips, which branch is the default one, and the pills drawn at each tip.</summary>
public sealed class HistoryGlobalRefSet
{
    private static readonly IReadOnlySet<GitObjectId> NoTips = new HashSet<GitObjectId>();
    private static readonly IReadOnlyDictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>> NoPills = new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>();
    private static readonly IReadOnlyList<StashEntry> NoStashes = [];

    public HistoryGlobalRefSet(
        GitObjectId headId,
        GitObjectId defaultTipId,
        IReadOnlySet<GitObjectId> tipIds,
        IReadOnlyDictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>> pillsById,
        IReadOnlyList<StashEntry> stashes)
    {
        HeadId = headId;
        DefaultTipId = defaultTipId;
        TipIds = tipIds;
        PillsById = pillsById;
        Stashes = stashes;
        StashById = stashes.DistinctBy(stash => stash.Id).ToDictionary(stash => stash.Id);
    }

    public static HistoryGlobalRefSet Empty { get; } = new(GitObjectId.Empty, GitObjectId.Empty, NoTips, NoPills, NoStashes);

    public GitObjectId HeadId { get; }

    /// <summary>The commit of the default branch, or empty when the repository has none.</summary>
    public GitObjectId DefaultTipId { get; }

    /// <summary>The commit of every branch, remote branch, tag, HEAD and worktree HEAD.</summary>
    public IReadOnlySet<GitObjectId> TipIds { get; }

    public IReadOnlyDictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>> PillsById { get; }

    public IReadOnlyList<StashEntry> Stashes { get; }

    public IReadOnlyDictionary<GitObjectId, StashEntry> StashById { get; }

    /// <summary>True when only the pills and the colours differ, so the commits already loaded still make up the map; the uncommitted node sits beside HEAD, so it ties the rows to HEAD.</summary>
    public bool HasSameRowSet(HistoryGlobalRefSet other, bool hasUncommittedNode)
    {
        return (HeadId == other.HeadId || !hasUncommittedNode)
            && Stashes.Count == other.Stashes.Count
            && Stashes.All(stash => other.StashById.ContainsKey(stash.Id));
    }
}

/// <summary>The ids of the commits the map invents: the uncommitted changes sit on top of HEAD like a child commit.</summary>
public static class HistoryGlobalIds
{
    private const byte FillByte = 0xFF;

    public static GitObjectId Uncommitted { get; } = GitObjectId.FromBytes(Enumerable.Repeat(FillByte, GitObjectId.Sha1ByteLength).ToArray());
}

/// <summary>The state of the working tree shown on the uncommitted node.</summary>
public readonly record struct HistoryGlobalUncommitted(int Count, int Staged, int Unstaged, int Conflicts)
{
    public static HistoryGlobalUncommitted None => default;

    public bool IsAny => Count > 0;
}
