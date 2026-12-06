using System.Windows.Controls;

namespace cGitDiff.Branch;

/// <summary>Status bar button that opens the branch picker; the host sets its DataContext to a BranchPickerViewModel.</summary>
public partial class BranchPickerButton : UserControl
{
    public BranchPickerButton()
    {
        InitializeComponent();
    }
}
