using System.Windows;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>The dialog of the askpass mode; it holds the answer only until the mode prints it.</summary>
public partial class ShellAskPassWindow : FluentWindow
{
    private bool isSecret;

    public ShellAskPassWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    /// <summary>The text the user typed after OK; empty before that.</summary>
    public string Answer { get; private set; } = string.Empty;

    public void Configure(string prompt, bool secret)
    {
        isSecret = secret;
        PromptText.Text = prompt;
        SecretInput.Visibility = secret ? Visibility.Visible : Visibility.Collapsed;
        PlainInput.Visibility = secret ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (isSecret)
        {
            SecretInput.Focus();
            return;
        }

        PlainInput.Focus();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        Answer = isSecret ? SecretInput.Password : PlainInput.Text;
        DialogResult = true;
    }
}
