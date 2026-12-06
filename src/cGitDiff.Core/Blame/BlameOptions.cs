namespace cGitDiff.Core.Blame;

/// <summary>The switches of one blame run; DetectMoves turns on -M and -C so moved and copied lines keep their first author.</summary>
public sealed record BlameOptions
{
    public bool IgnoreWhitespace { get; init; }

    public bool DetectMoves { get; init; }

    /// <summary>Hides the commits listed in .git-blame-ignore-revs when that file exists.</summary>
    public bool HonorIgnoreRevsFile { get; init; } = true;

    public static BlameOptions Standard => new();
}
