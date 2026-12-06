using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>What a palette row stands for; the kind is also the label shown at its right edge.</summary>
public enum PaletteItemKind
{
    Command,
    Branch,
    Remote,
    Tag,
    File,
    Commit,
}

/// <summary>One row of the palette: its text, the characters to highlight and what happens when it is chosen.</summary>
public sealed record PaletteItem(
    PaletteItemKind Kind,
    string Label,
    string? Shortcut,
    SymbolRegular Icon,
    IReadOnlyList<int> Highlights,
    Func<Task> Activate)
{
    /// <summary>The identity of a command row, so choosing it can be remembered; null for other kinds.</summary>
    public string? CommandId { get; init; }

    public string KindText => Kind.ToString();

    public bool HasShortcut => Shortcut is not null;
}
