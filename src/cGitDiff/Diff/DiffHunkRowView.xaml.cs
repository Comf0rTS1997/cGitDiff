using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>The overlay of a hunk header row: the range text and the stage, unstage and discard buttons; its DataContext is a DiffHunkRowItem.</summary>
public partial class DiffHunkRowView : UserControl
{
    public DiffHunkRowView()
    {
        InitializeComponent();
    }
}
