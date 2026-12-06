using System.Windows.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Branches and upstream section; its DataContext is a RepoSettingsBranchesViewModel.</summary>
public partial class RepoSettingsBranchesView : UserControl
{
    public RepoSettingsBranchesView()
    {
        InitializeComponent();
    }
}
