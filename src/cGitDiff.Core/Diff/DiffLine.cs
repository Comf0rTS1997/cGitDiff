namespace cGitDiff.Core.Diff;

/// <summary>One hunk line; a line number is 0 on the side the line does not exist on, and Text keeps a trailing carriage return of a CRLF file.</summary>
public readonly record struct DiffLine(DiffLineKind Kind, int OldLineNumber, int NewLineNumber, string Text)
{
    private const char CarriageReturn = '\r';

    /// <summary>The text without the trailing carriage return, for showing.</summary>
    public string DisplayText => Text.Length > 0 && Text[^1] == CarriageReturn ? Text[..^1] : Text;
}
