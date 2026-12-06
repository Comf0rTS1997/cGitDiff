namespace cGitDiff.Core.History;

/// <summary>What one lane segment of a graph row draws; the node sits at mid-height of its row.</summary>
public enum HistoryGraphSegmentKind : byte
{
    /// <summary>A vertical line at lane From over the full row height.</summary>
    Through,

    /// <summary>A line from lane From at the top edge down to the node at lane To.</summary>
    Incoming,

    /// <summary>A line from the node at lane From down to lane To at the bottom edge.</summary>
    Outgoing,

    /// <summary>A fading line from the top edge to the middle of lane From, where a long idle lane was cut.</summary>
    CollapsedEnd,

    /// <summary>A short fading line from the node at lane From down, for a parent that got no lane.</summary>
    CollapsedStart,

    /// <summary>A short fading line from above into the node at lane From, where a cut lane picks up again.</summary>
    CollapsedResume,
}

/// <summary>One drawn piece of a graph row; the colour is an index into the eight GraphLane brushes.</summary>
public readonly record struct HistoryGraphSegment(ushort From, ushort To, HistoryGraphSegmentKind Kind, byte Colour);
