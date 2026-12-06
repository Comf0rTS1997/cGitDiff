namespace cGitDiff.Core.Diff;

/// <summary>Diff settings; ContextLines is FullFileContext to show the whole file.</summary>
public sealed record DiffOptions(int ContextLines, DiffWhitespaceMode Whitespace)
{
    public const int FullFileContext = -1;

    public const int DefaultContextLines = 3;

    public static DiffOptions Standard { get; } = new(DefaultContextLines, DiffWhitespaceMode.Show);
}
