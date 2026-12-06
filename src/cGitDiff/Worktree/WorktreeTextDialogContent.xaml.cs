using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Worktree;

/// <summary>The body of the Lock and Move dialogs; its DataContext is a WorktreeTextDialogViewModel.</summary>
public partial class WorktreeTextDialogContent : UserControl
{
    public WorktreeTextDialogContent()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var box = DataContext is WorktreeTextDialogViewModel { UsesCodeFont: true } ? CodeBox : PlainBox;
        box.Focus();
        box.SelectAll();
    }
}
