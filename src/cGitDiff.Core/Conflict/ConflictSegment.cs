namespace cGitDiff.Core.Conflict;

/// <summary>A run of a conflicted file, either lines both sides agree on or one conflict chunk; lines carry their own line endings.</summary>
public abstract record ConflictSegment;

/// <summary>Lines outside any conflict.</summary>
public sealed record ConflictCommonSegment(IReadOnlyList<string> Lines) : ConflictSegment;

/// <summary>One conflict between the markers; Base is null unless the markers were written in diff3 style, and the marker size and ending are kept so an unresolved chunk renders as it was read.</summary>
public sealed record ConflictChunk(
    IReadOnlyList<string> Ours,
    IReadOnlyList<string>? Base,
    IReadOnlyList<string> Theirs,
    string OursLabel,
    string? BaseLabel,
    string TheirsLabel,
    int MarkerSize,
    string MarkerEnding) : ConflictSegment
{
    public IReadOnlyList<string> LinesFor(ConflictResolution resolution)
    {
        return resolution switch
        {
            ConflictResolution.Ours => Ours,
            ConflictResolution.Theirs => Theirs,
            ConflictResolution.OursThenTheirs => [.. Ours, .. Theirs],
            ConflictResolution.TheirsThenOurs => [.. Theirs, .. Ours],
            _ => MarkerLines(),
        };
    }

    private List<string> MarkerLines()
    {
        var lines = new List<string> { Marker(ConflictMarkers.Open, OursLabel) };
        lines.AddRange(Ours);

        if (Base is not null)
        {
            lines.Add(Marker(ConflictMarkers.BaseSeparator, BaseLabel));
            lines.AddRange(Base);
        }

        lines.Add(Marker(ConflictMarkers.Separator, null));
        lines.AddRange(Theirs);
        lines.Add(Marker(ConflictMarkers.Close, TheirsLabel));
        return lines;
    }

    private string Marker(string mark, string? label)
    {
        var line = new string(mark[0], MarkerSize);
        return (string.IsNullOrEmpty(label) ? line : line + ' ' + label) + MarkerEnding;
    }
}
