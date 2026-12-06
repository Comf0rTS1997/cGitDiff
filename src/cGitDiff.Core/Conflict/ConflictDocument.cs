using System.Text;
using System.Text.RegularExpressions;

namespace cGitDiff.Core.Conflict;

/// <summary>A conflicted file split into common runs and conflict chunks, able to render the panes of the three-way view; every line keeps its own ending.</summary>
public sealed partial class ConflictDocument
{
    public const string NoLinesPlaceholder = "(no lines on this side)";

    public ConflictDocument(IReadOnlyList<ConflictSegment> segments, string lineEnding, bool endsWithNewline)
    {
        Segments = segments;
        LineEnding = lineEnding;
        EndsWithNewline = endsWithNewline;
        Chunks = segments.OfType<ConflictChunk>().ToList();
    }

    public IReadOnlyList<ConflictSegment> Segments { get; }

    public IReadOnlyList<ConflictChunk> Chunks { get; }

    /// <summary>The ending of the first line that has one; it is only used for the placeholder row, because real lines keep their own.</summary>
    public string LineEnding { get; }

    public bool EndsWithNewline { get; }

    public int ChunkCount => Chunks.Count;

    /// <summary>True when every chunk carries the common ancestor, which diff3 and zdiff3 markers do.</summary>
    public bool HasBase => Chunks.Count > 0 && Chunks.All(chunk => chunk.Base is not null);

    public static ConflictDocument Parse(string text)
    {
        return ConflictMarkerParser.Parse(text);
    }

    /// <summary>The pane of one side: the common lines plus that side of every chunk; an empty side shows a placeholder line so the chunk still has a row.</summary>
    public ConflictPane BuildSidePane(ConflictSide side)
    {
        return Build(chunk => SideLines(chunk, side));
    }

    /// <summary>The result text for the choices, one per chunk; an unresolved chunk keeps its markers.</summary>
    public ConflictPane BuildResult(IReadOnlyList<ConflictResolution> choices)
    {
        if (choices.Count != Chunks.Count)
        {
            throw new ArgumentException("There must be one choice per conflict chunk.", nameof(choices));
        }

        var index = 0;
        return Build(chunk => chunk.LinesFor(choices[index++]));
    }

    public string Render(IReadOnlyList<ConflictResolution> choices)
    {
        return BuildResult(choices).Text;
    }

    private static int RowsOf(IReadOnlyList<string> lines)
    {
        return lines.Sum(line => Math.Max(1, BreakPattern().Count(line)));
    }

    private IReadOnlyList<string> SideLines(ConflictChunk chunk, ConflictSide side)
    {
        var lines = side == ConflictSide.Ours ? chunk.Ours : chunk.Theirs;
        return lines.Count == 0 ? [NoLinesPlaceholder + LineEnding] : lines;
    }

    private ConflictPane Build(Func<ConflictChunk, IReadOnlyList<string>> chunkLines)
    {
        var text = new StringBuilder();
        var ranges = new List<ConflictLineRange>(Chunks.Count);
        var row = 0;

        foreach (var segment in Segments)
        {
            if (segment is ConflictCommonSegment common)
            {
                common.Lines.ToList().ForEach(line => text.Append(line));
                row += RowsOf(common.Lines);
                continue;
            }

            var lines = chunkLines((ConflictChunk)segment);
            var rows = RowsOf(lines);
            ranges.Add(new ConflictLineRange(row, rows));
            lines.ToList().ForEach(line => text.Append(line));
            row += rows;
        }

        return new ConflictPane(text.ToString(), ranges);
    }

    /// <summary>The editor starts a new row at every CRLF, LF or lone CR, so a lone CR inside a line counts as a break too.</summary>
    [GeneratedRegex("\r\n|\r|\n")]
    private static partial Regex BreakPattern();
}
