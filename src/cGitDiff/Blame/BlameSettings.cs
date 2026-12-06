namespace cGitDiff.Blame;

/// <summary>The blame switches the user last chose, kept for the next file.</summary>
public sealed record BlameSettings
{
    public bool IgnoreWhitespace { get; init; }

    public bool DetectMoves { get; init; }
}
