namespace cGitDiff.Picker;

/// <summary>A run of label text that is either plain or part of the filter match.</summary>
public sealed record PickerLabelSegment(string Text, bool IsMatch);

/// <summary>The two halves of a label: the head that may shrink to an ellipsis and the tail that always stays visible.</summary>
public sealed record PickerLabelParts(IReadOnlyList<PickerLabelSegment> Head, IReadOnlyList<PickerLabelSegment> Tail);

/// <summary>Splits a long name so its distinguishing end stays readable, like the Visual Studio branch list.</summary>
public static class PickerLabelSplitter
{
    public const int TailLength = 18;

    public static PickerLabelParts Split(string label, int matchStart, int matchLength)
    {
        var cut = label.Length > TailLength * 2 ? label.Length - TailLength : label.Length;
        var matchEnd = matchStart < 0 ? -1 : matchStart + matchLength;
        return new PickerLabelParts(
            Segments(label[..cut], 0, matchStart, matchEnd),
            Segments(label[cut..], cut, matchStart, matchEnd));
    }

    private static List<PickerLabelSegment> Segments(string text, int offset, int matchStart, int matchEnd)
    {
        var segments = new List<PickerLabelSegment>();
        var from = Math.Clamp(matchStart - offset, 0, text.Length);
        var to = Math.Clamp(matchEnd - offset, 0, text.Length);
        if (matchStart < 0 || from >= to)
        {
            AddIfNotEmpty(segments, text, false);
            return segments;
        }

        AddIfNotEmpty(segments, text[..from], false);
        AddIfNotEmpty(segments, text[from..to], true);
        AddIfNotEmpty(segments, text[to..], false);
        return segments;
    }

    private static void AddIfNotEmpty(List<PickerLabelSegment> segments, string text, bool isMatch)
    {
        if (text.Length > 0)
        {
            segments.Add(new PickerLabelSegment(text, isMatch));
        }
    }
}
