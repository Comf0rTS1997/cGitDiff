using System.Windows.Controls;

namespace cGitDiff.Shell;

/// <summary>The status bar; the host sets its DataContext to a ShellStatusBarViewModel.</summary>
public partial class ShellStatusBar : UserControl
{
    public ShellStatusBar()
    {
        InitializeComponent();
    }
}
