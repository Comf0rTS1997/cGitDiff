using System.Windows.Controls;

namespace cGitDiff.Patch;

/// <summary>The Apply patch dialog body; its DataContext is a PatchDialogViewModel.</summary>
public partial class PatchDialogContent : UserControl
{
    public PatchDialogContent()
    {
        InitializeComponent();
        Loaded += (_, _) => FileBox.Focus();
    }
}
