using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Compare;

/// <summary>The heading of a group of the list, such as "Only in feature (2)" or "Files changed (4)".</summary>
public sealed partial class CompareGroupHeaderRow : CompareRow
{
    [ObservableProperty]
    private string text = string.Empty;

    public override bool IsGroupHeader => true;
}
