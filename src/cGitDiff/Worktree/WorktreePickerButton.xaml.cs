using System.Windows.Controls;

namespace cGitDiff.Worktree;

/// <summary>Status bar button that opens the worktree picker; the host sets its DataContext to a WorktreePickerViewModel.</summary>
public partial class WorktreePickerButton : UserControl
{
    public WorktreePickerButton()
    {
        InitializeComponent();
    }
}
