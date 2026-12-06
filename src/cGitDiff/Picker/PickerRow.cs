using Wpf.Ui.Controls;

namespace cGitDiff.Picker;

/// <summary>One row of a picker list, described without WPF objects so filtering thousands of them stays cheap.</summary>
public sealed record PickerRow(string Id, string Label)
{
    /// <summary>Extra text the filter also matches, such as the branch of a worktree.</summary>
    public string? FindText { get; init; }

    public SymbolRegular Icon { get; init; }

    /// <summary>Draws the green up-arrow dot on the icon for a branch that tracks an upstream.</summary>
    public bool ShowsUpstreamBadge { get; init; }

    public IReadOnlyList<PickerBadge> Badges { get; init; } = [];

    public string ToolTip { get; init; } = string.Empty;

    public bool IsCurrent { get; init; }

    /// <summary>A disabled row cannot be activated but keeps its right-click menu.</summary>
    public bool IsDisabled { get; init; }
}
