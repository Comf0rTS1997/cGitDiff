using System.Windows.Controls;

namespace cGitDiff.Dialogs;

public partial class DialogPromptContent : UserControl
{
    public DialogPromptContent()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Input.Focus();
            Input.SelectAll();
        };
    }
}
