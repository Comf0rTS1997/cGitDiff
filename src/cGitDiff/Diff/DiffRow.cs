namespace cGitDiff.Diff;

/// <summary>What one document line of a diff pane is.</summary>
public enum DiffRowKind
{
    Code,
    HunkHeader,
    Gap,
    Filler,
    Marker,
}

/// <summary>Whether a code row was added, removed or is unchanged context.</summary>
public enum DiffRowChange
{
    None,
    Added,
    Removed,
}

/// <summary>The facts about one document line: what it is, which hunk line it shows, its numbers and the row that holds its word-diff partner.</summary>
public readonly record struct DiffRow(DiffRowKind Kind, DiffRowChange Change, int HunkIndex, int LineIndex, int OldLineNumber, int NewLineNumber, int PairRow)
{
    public const int None = -1;

    public bool IsChange => Kind == DiffRowKind.Code && Change != DiffRowChange.None;

    /// <summary>True for a hunk's header, lines and alignment fillers; a collapsed region and the context revealed from it belong to no hunk.</summary>
    public bool IsInHunk => Kind is DiffRowKind.HunkHeader or DiffRowKind.Filler || (Kind is DiffRowKind.Code or DiffRowKind.Marker && LineIndex != None);

    public static DiffRow Special(DiffRowKind kind, int hunkIndex)
    {
        return new DiffRow(kind, DiffRowChange.None, hunkIndex, None, 0, 0, None);
    }
}
