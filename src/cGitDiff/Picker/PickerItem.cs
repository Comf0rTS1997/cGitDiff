using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Picker;

/// <summary>A row that passed the filter, with the span of its label to highlight.</summary>
public sealed partial class PickerItem : ObservableObject
{
    public const int NoMatch = -1;

    [ObservableProperty]
    private string toolTip;

    public PickerItem(PickerRow row, int matchStart, int matchLength)
    {
        Row = row;
        MatchStart = matchStart;
        MatchLength = matchLength;
        toolTip = row.ToolTip;
    }

    public PickerRow Row { get; }

    public int MatchStart { get; }

    public int MatchLength { get; }
}
