using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>Compares two versions of an image side by side, with a swipe or as an onion skin; its DataContext is the DiffViewModel.</summary>
public partial class DiffImagePanel : UserControl
{
    public DiffImagePanel()
    {
        InitializeComponent();
    }
}
