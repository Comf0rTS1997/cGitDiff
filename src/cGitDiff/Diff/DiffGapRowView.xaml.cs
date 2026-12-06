using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>The overlay of a collapsed-lines row: how many lines are hidden and the Expand up, down and all buttons; its DataContext is a DiffGapRowItem.</summary>
public partial class DiffGapRowView : UserControl
{
    public DiffGapRowView()
    {
        InitializeComponent();
    }
}
