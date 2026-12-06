namespace cGitDiff.History;

/// <summary>Which highlight group a legend entry stands for, which picks its dot.</summary>
public enum HistoryGlobalLegendKind
{
    Default,
    Current,
    Other,
    Stash,
    Lost,
    Bisect,
    Uncommitted,
}

/// <summary>One entry of the legend: the compact line shows the dot and the count, the unfolded legend the name and the note too.</summary>
public sealed record HistoryGlobalLegendItem(HistoryGlobalLegendKind Kind, string Name, int Count, string Note)
{
    /// <summary>The unfolded text on one line, so the compact line can name what a dot stands for, such as the branch picked as the default.</summary>
    public string Tooltip => Name + Note;
}

/// <summary>One ref of a tooltip: its kind word, its name shown bold, and the separator that follows it.</summary>
public sealed record HistoryGlobalTooltipRef(string Kind, string Name, string Separator);

/// <summary>What the hover tooltip of a node says; empty parts stay out of the tooltip.</summary>
public sealed record HistoryGlobalTooltip(string Title, string TimeText, string Message, string Author, IReadOnlyList<HistoryGlobalTooltipRef> Refs, string Note)
{
    public bool HasTitle => Title.Length > 0;

    public bool HasAuthor => Author.Length > 0;

    public bool HasRefs => Refs.Count > 0;

    public bool HasNote => Note.Length > 0;

    /// <summary>True when the note sits under a divider, as the reflog note of a lost commit does.</summary>
    public bool IsNoteRuled { get; init; }

    public bool HasRuledNote => HasNote && IsNoteRuled;

    public bool HasPlainNote => HasNote && !IsNoteRuled;
}
