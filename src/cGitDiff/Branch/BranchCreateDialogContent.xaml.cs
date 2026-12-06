using System.Windows.Controls;

namespace cGitDiff.Branch;

/// <summary>The New branch dialog body; its DataContext is a BranchCreateDialogViewModel.</summary>
public partial class BranchCreateDialogContent : UserControl
{
    public BranchCreateDialogContent()
    {
        InitializeComponent();
        Loaded += (_, _) => NameBox.Focus();
    }
}
