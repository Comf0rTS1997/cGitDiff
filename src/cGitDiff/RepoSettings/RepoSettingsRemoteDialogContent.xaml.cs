using System.Windows.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Add remote dialog body; its DataContext is a RepoSettingsRemoteDialogViewModel.</summary>
public partial class RepoSettingsRemoteDialogContent : UserControl
{
    public RepoSettingsRemoteDialogContent()
    {
        InitializeComponent();
        Loaded += (_, _) => NameBox.Focus();
    }
}
