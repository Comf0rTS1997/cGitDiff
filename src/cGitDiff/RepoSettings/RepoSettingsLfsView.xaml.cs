using System.Windows.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Git LFS section; its DataContext is a RepoSettingsLfsViewModel.</summary>
public partial class RepoSettingsLfsView : UserControl
{
    public RepoSettingsLfsView()
    {
        InitializeComponent();
    }
}
