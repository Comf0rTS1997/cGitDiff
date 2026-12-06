using System.Windows.Controls;

namespace cGitDiff.Shell;

/// <summary>The state bars; the host sets its DataContext to a ShellStateBarViewModel.</summary>
public partial class ShellStateBar : UserControl
{
    public ShellStateBar()
    {
        InitializeComponent();
    }
}
