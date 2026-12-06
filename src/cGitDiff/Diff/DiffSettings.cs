using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

/// <summary>Settings of the diff surfaces: layout, context, whitespace, highlighting and the code font.</summary>
public sealed record DiffSettings
{
    public const int DefaultLargeThresholdLines = 10000;
    public const double DefaultCodeFontSize = 12.5;
    public const int DefaultTabWidth = 4;

    /// <summary>A file with more lines than this opens collapsed even where the whole file is shown, because showing it costs a pass over every line.</summary>
    public const int WholeFileMaxLines = 200_000;

    public DiffViewMode Mode { get; init; } = DiffViewMode.Split;

    /// <summary>Lines of context around a change; DiffOptions.FullFileContext asks git for the whole file, which also merges the hunks.</summary>
    public int ContextLines { get; init; } = DiffOptions.DefaultContextLines;

    /// <summary>True opens a diff with the unchanged regions collapsed; false opens it showing them, from the file, between the same hunks.</summary>
    public bool CollapseUnchanged { get; init; }

    public DiffWhitespaceMode Whitespace { get; init; } = DiffWhitespaceMode.Show;

    public bool WordDiff { get; init; } = true;

    public bool SyntaxHighlighting { get; init; } = true;

    /// <summary>A file diff with more changed lines than this waits behind a Load diff button.</summary>
    public int LargeThresholdLines { get; init; } = DefaultLargeThresholdLines;

    /// <summary>The code font family, or null to use the CodeFontFamily resource.</summary>
    public string? CodeFontFamily { get; init; }

    public double CodeFontSize { get; init; } = DefaultCodeFontSize;

    public int TabWidth { get; init; } = DefaultTabWidth;

    public bool ShowWhitespace { get; init; }

    public DiffOptions ToOptions()
    {
        return new DiffOptions(ContextLines, Whitespace);
    }
}
