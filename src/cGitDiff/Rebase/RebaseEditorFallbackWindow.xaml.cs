using System.Windows;
using Wpf.Ui.Controls;

namespace cGitDiff.Rebase;

/// <summary>A plain text editor for the file of an editor mode that found no app waiting for it.</summary>
public partial class RebaseEditorFallbackWindow : FluentWindow
{
    public RebaseEditorFallbackWindow()
    {
        InitializeComponent();
    }

    /// <summary>The text after OK; empty before that.</summary>
    public string EditedText { get; private set; } = string.Empty;

    public void Configure(string title, string content)
    {
        Title = title;
        Bar.Title = title;
        Editor.Text = content;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        EditedText = Editor.Text;
        DialogResult = true;
    }
}
