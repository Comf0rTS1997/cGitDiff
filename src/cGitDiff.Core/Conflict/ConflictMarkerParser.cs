using System.Text.RegularExpressions;

namespace cGitDiff.Core.Conflict;

/// <summary>Splits a file with conflict markers, in merge or diff3 style, into segments; every line keeps its own line ending.</summary>
public static partial class ConflictMarkerParser
{
    private const string CrLf = "\r\n";
    private const string Lf = "\n";
    private const char LineFeed = '\n';
    private const char SeparatorCharacter = '=';
    private const string UnclosedMessage = "The conflict markers are not closed: the chunk starting at line {0} has no closing marker.";
    private const string BrokenMessage = "The conflict markers are malformed at line {0}.";

    private enum Part
    {
        Ours,
        Base,
        Theirs,
    }

    public static ConflictDocument Parse(string text)
    {
        var lines = SplitLines(text);
        var segments = new List<ConflictSegment>();
        var common = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var open = OpenPattern().Match(ContentOf(lines[i]));

            if (!open.Success)
            {
                common.Add(lines[i]);
                continue;
            }

            if (common.Count > 0)
            {
                segments.Add(new ConflictCommonSegment(common));
                common = [];
            }

            segments.Add(ReadChunk(lines, ref i, open));
        }

        if (common.Count > 0)
        {
            segments.Add(new ConflictCommonSegment(common));
        }

        return new ConflictDocument(segments, FirstEnding(lines), text.EndsWith(Lf, StringComparison.Ordinal));
    }

    /// <summary>True when the text holds a conflict marker of any kind, a complete block, an unclosed one, or a stray open, base or closing line.</summary>
    public static bool ContainsMarkers(string text)
    {
        if (text.AsSpan().IndexOfAny(ConflictMarkers.Open[0], ConflictMarkers.BaseSeparator[0], ConflictMarkers.Close[0]) < 0)
        {
            return false;
        }

        return SplitLines(text).Select(ContentOf).Any(line => OpenPattern().IsMatch(line) || BasePattern().IsMatch(line) || ClosePattern().IsMatch(line));
    }

    /// <summary>Splits after every line feed, so a CRLF stays with its line and a lone CR is just a character of the line.</summary>
    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        var start = 0;

        for (var i = text.IndexOf(LineFeed); i >= 0; i = text.IndexOf(LineFeed, start))
        {
            lines.Add(text[start..(i + 1)]);
            start = i + 1;
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return lines;
    }

    private static string ContentOf(string line)
    {
        return line.EndsWith(CrLf, StringComparison.Ordinal) ? line[..^2] : line.EndsWith(Lf, StringComparison.Ordinal) ? line[..^1] : line;
    }

    private static string EndingOf(string line)
    {
        return line.EndsWith(CrLf, StringComparison.Ordinal) ? CrLf : line.EndsWith(Lf, StringComparison.Ordinal) ? Lf : string.Empty;
    }

    private static string FirstEnding(List<string> lines)
    {
        var first = lines.Select(EndingOf).FirstOrDefault(ending => ending.Length > 0);
        return first ?? Lf;
    }

    private static ConflictChunk ReadChunk(List<string> lines, ref int index, Match open)
    {
        var start = index;
        var markerSize = open.Groups["marks"].Length;
        var ending = EndingOf(lines[start]);
        var oursLabel = open.Groups["label"].Value;
        var ours = new List<string>();
        List<string>? baseLines = null;
        var theirs = new List<string>();
        string? baseLabel = null;
        var part = Part.Ours;

        for (index++; index < lines.Count; index++)
        {
            var content = ContentOf(lines[index]);
            var close = ClosePattern().Match(content);

            if (close.Success && close.Groups["marks"].Length == markerSize)
            {
                return part == Part.Theirs
                    ? new ConflictChunk(ours, baseLines, theirs, oursLabel, baseLabel, close.Groups["label"].Value, markerSize, ending)
                    : throw new InvalidDataException(string.Format(BrokenMessage, index + 1));
            }

            var baseMarker = BasePattern().Match(content);

            if (part == Part.Ours && baseMarker.Success && baseMarker.Groups["marks"].Length == markerSize)
            {
                part = Part.Base;
                baseLines = [];
                baseLabel = baseMarker.Groups["label"].Value;
                continue;
            }

            if (part != Part.Theirs && IsSeparator(content, markerSize))
            {
                part = Part.Theirs;
                continue;
            }

            LinesOf(part, ours, baseLines, theirs).Add(lines[index]);
        }

        throw new InvalidDataException(string.Format(UnclosedMessage, start + 1));
    }

    private static List<string> LinesOf(Part part, List<string> ours, List<string>? baseLines, List<string> theirs)
    {
        return part switch
        {
            Part.Ours => ours,
            Part.Base => baseLines!,
            _ => theirs,
        };
    }

    private static bool IsSeparator(string line, int markerSize)
    {
        return line.Length == markerSize && line.All(character => character == SeparatorCharacter);
    }

    [GeneratedRegex(@"^(?<marks><{7,})(?: (?<label>.*))?$")]
    private static partial Regex OpenPattern();

    [GeneratedRegex(@"^(?<marks>\|{7,})(?: (?<label>.*))?$")]
    private static partial Regex BasePattern();

    [GeneratedRegex(@"^(?<marks>>{7,})(?: (?<label>.*))?$")]
    private static partial Regex ClosePattern();
}
