using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>An immutable copy of the commit topology that any thread can read; parents and children are CSR int arrays.</summary>
public sealed class HistoryCommitSnapshot
{
    private readonly int[] parentOffsets;
    private readonly int[] parents;
    private readonly int[] childOffsets;
    private readonly int[] children;

    internal HistoryCommitSnapshot(
        int count,
        int version,
        GitObjectId[] ids,
        long[] authorTimes,
        long[] committerTimes,
        int[] parentOffsets,
        int[] parents,
        int[] childOffsets,
        int[] children,
        int[] topoOrder)
    {
        Count = count;
        Version = version;
        Ids = ids;
        AuthorTimes = authorTimes;
        CommitterTimes = committerTimes;
        TopoOrder = topoOrder;
        this.parentOffsets = parentOffsets;
        this.parents = parents;
        this.childOffsets = childOffsets;
        this.children = children;
    }

    public int Count { get; }

    /// <summary>The store version the copy was taken at.</summary>
    public int Version { get; }

    public ReadOnlyMemory<GitObjectId> Ids { get; }

    public ReadOnlyMemory<long> AuthorTimes { get; }

    public ReadOnlyMemory<long> CommitterTimes { get; }

    /// <summary>Children before parents.</summary>
    public ReadOnlyMemory<int> TopoOrder { get; }

    /// <summary>All parent links; one commit's parents are the slice between its ParentOffsets entries, MissingParent where not loaded.</summary>
    public ReadOnlySpan<int> ParentLinks => parents;

    /// <summary>Count + 1 offsets into ParentLinks.</summary>
    public ReadOnlySpan<int> ParentOffsets => parentOffsets;

    /// <summary>All child links, grouped by parent in ascending child index.</summary>
    public ReadOnlySpan<int> ChildLinks => children;

    /// <summary>Count + 1 offsets into ChildLinks.</summary>
    public ReadOnlySpan<int> ChildOffsets => childOffsets;

    public ReadOnlySpan<int> ParentsOf(int index)
    {
        return parents.AsSpan(parentOffsets[index], parentOffsets[index + 1] - parentOffsets[index]);
    }

    public ReadOnlySpan<int> ChildrenOf(int index)
    {
        return children.AsSpan(childOffsets[index], childOffsets[index + 1] - childOffsets[index]);
    }
}
