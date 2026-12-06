using System.Windows.Controls;

namespace cGitDiff.Picker;

/// <summary>The read-only commit line of the New branch and Add worktree dialogs; its DataContext is a PickerCommitSummary.</summary>
public partial class PickerCommitLine : UserControl
{
    public PickerCommitLine()
    {
        InitializeComponent();
    }
}
