using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace cGitDiff.Core.History;

/// <summary>The highlight group of a node, which decides its colour on the map.</summary>
public enum HistoryGlobalNodeClass : byte
{
    Default,
    Current,
    Other,
    Lost,
    Stash,
    Uncommitted,
}

[Flags]
public enum HistoryGlobalNodeFlags : byte
{
    None = 0,
    Hit = 1,
    InBisect = 2,
    Head = 4,
}

public readonly record struct HistoryGlobalNodeDraw(int Row, double X, double Y, HistoryGlobalNodeClass Class, HistoryGlobalNodeFlags Flags);

/// <summary>One child-to-parent edge; TravelY is NaN when the lane was cut, which draws only a stub at the child.</summary>
public readonly record struct HistoryGlobalEdgeDraw(double ChildX, double ChildY, double ParentX, double ParentY, double TravelY, HistoryGlobalNodeClass Class, int ChildRow)
{
    public bool IsCut => double.IsNaN(TravelY);
}

/// <summary>One label strip: the pills of a tip, drawn in a rectangle that touches no other label, node or curve.</summary>
public readonly record struct HistoryGlobalLabelDraw(int Row, double Left, double Top, double Width, bool IsHit, ImmutableArray<HistoryGlobalPill> Pills);

/// <summary>A merged stretch of one lane for the zoomed-out map.</summary>
public readonly record struct HistoryGlobalRunDraw(double X0, double X1, double Y, HistoryGlobalNodeClass Class, HistoryGlobalNodeFlags Flags);

/// <summary>The result of one viewport query; reuse one instance per caller, it is cleared by every query.</summary>
public sealed class HistoryGlobalDrawList
{
    private const int StartCapacity = 256;

    private readonly List<HistoryGlobalNodeDraw> nodes = new(StartCapacity);
    private readonly List<HistoryGlobalEdgeDraw> edges = new(StartCapacity);
    private readonly List<HistoryGlobalLabelDraw> labels = [];
    private readonly List<HistoryGlobalRunDraw> runs = [];

    public ReadOnlySpan<HistoryGlobalNodeDraw> Nodes => CollectionsMarshal.AsSpan(nodes);

    public ReadOnlySpan<HistoryGlobalEdgeDraw> Edges => CollectionsMarshal.AsSpan(edges);

    public ReadOnlySpan<HistoryGlobalLabelDraw> Labels => CollectionsMarshal.AsSpan(labels);

    public ReadOnlySpan<HistoryGlobalRunDraw> Runs => CollectionsMarshal.AsSpan(runs);

    public int DrawableCount => nodes.Count + edges.Count + labels.Count + runs.Count;

    /// <summary>True while a search is active, so the canvas fades everything that is not a hit.</summary>
    public bool IsSearching { get; internal set; }

    /// <summary>True while a bisect is active, so the canvas fades commits outside the range.</summary>
    public bool IsBisecting { get; internal set; }

    /// <summary>The highlight version the data was read at; chunks built from it are stale once it changes.</summary>
    public long HighlightVersion { get; internal set; }

    internal int[] OverviewCounts { get; set; } = [];

    internal void Clear()
    {
        nodes.Clear();
        edges.Clear();
        labels.Clear();
        runs.Clear();
    }

    internal void ClearRuns()
    {
        runs.Clear();
    }

    internal void Add(HistoryGlobalNodeDraw node)
    {
        nodes.Add(node);
    }

    internal void Add(HistoryGlobalEdgeDraw edge)
    {
        edges.Add(edge);
    }

    internal void Add(HistoryGlobalLabelDraw label)
    {
        labels.Add(label);
    }

    internal void Add(HistoryGlobalRunDraw run)
    {
        runs.Add(run);
    }
}
