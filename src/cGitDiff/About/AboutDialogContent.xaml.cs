using System.Windows.Controls;
using System.Windows.Navigation;

namespace cGitDiff.About;

/// <summary>The body of the About dialog; the dialog service shows it with Copy version info and Close.</summary>
public partial class AboutDialogContent : UserControl
{
    public AboutDialogContent()
    {
        InitializeComponent();
    }

    private void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        if (DataContext is AboutViewModel viewModel)
        {
            viewModel.OpenLinkCommand.Execute(e.Uri.AbsoluteUri);
        }

        e.Handled = true;
    }
}
