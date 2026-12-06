using System.Windows.Controls;

namespace cGitDiff.Stash;

/// <summary>The Stash changes dialog body; its DataContext is a StashCreateDialogViewModel.</summary>
public partial class StashCreateDialogContent : UserControl
{
    public StashCreateDialogContent()
    {
        InitializeComponent();
        Loaded += (_, _) => MessageBox.Focus();
    }
}
