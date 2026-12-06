using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Shell;

/// <summary>The fields of the Clone and Create repository dialogs; the dialog service supplies the view model.</summary>
public partial class ShellRepositoryDialogContent : UserControl
{
    public ShellRepositoryDialogContent()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var first = UrlInput.IsVisible ? UrlInput : FolderInput;
        first.Focus();
    }
}
