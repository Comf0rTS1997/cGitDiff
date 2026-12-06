using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Shell;

/// <summary>The git log drawer; the host sets its DataContext to a ShellGitLogViewModel and the list follows new commands.</summary>
public partial class ShellGitLog : UserControl
{
    public ShellGitLog()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ShellGitLogViewModel previous)
        {
            previous.Rows.CollectionChanged -= OnRowsChanged;
        }

        if (e.NewValue is ShellGitLogViewModel current)
        {
            current.Rows.CollectionChanged += OnRowsChanged;
        }
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is { Count: > 0 } added)
        {
            Rows.ScrollIntoView(added[^1]);
        }
    }
}
