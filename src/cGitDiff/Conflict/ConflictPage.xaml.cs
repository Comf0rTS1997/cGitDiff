using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace cGitDiff.Conflict;

/// <summary>The Conflict page view: it wires the panes to the view model and holds no logic of its own.</summary>
public partial class ConflictPage : UserControl
{
    private ConflictViewModel? model;
    private ConflictTextPane? lastPane;

    public ConflictPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        ResultPane.TextEdited += OnResultEdited;
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Find, OnFind));

        foreach (var pane in new[] { OursPane, TheirsPane, BasePane, ResultPane })
        {
            pane.GotKeyboardFocus += (_, _) => NoteFocus(pane);
        }
    }

    /// <summary>Remembers which pane the user was in last, for the find panel to open on.</summary>
    internal void NoteFocus(ConflictTextPane pane)
    {
        lastPane = pane;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (model is not null)
        {
            model.FindRequested -= OnFindRequested;
        }

        model = e.NewValue as ConflictViewModel;

        if (model is not null)
        {
            model.FindRequested += OnFindRequested;
        }
    }

    /// <summary>Ctrl+F outside a pane, for example in the file list, searches the pane that had the focus last, or the result.</summary>
    private void OnFind(object sender, ExecutedRoutedEventArgs e)
    {
        OpenSearch();
        e.Handled = true;
    }

    private void OnFindRequested(object? sender, EventArgs e)
    {
        OpenSearch();
    }

    private void OpenSearch()
    {
        (lastPane ?? ResultPane).OpenSearch();
    }

    private void OnResultEdited(object? sender, EventArgs e)
    {
        model?.OnResultEdited(ResultPane.Document.Text);
    }
}
