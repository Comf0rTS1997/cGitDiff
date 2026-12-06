using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Reflog;

/// <summary>The reflog of a repository in a window of its own; it wires the list and its menu to the view model.</summary>
public partial class ReflogWindow : FluentWindow
{
    private const string KeyPrefix = "Reflog:";
    private const double LoadMoreDistance = 200;

    private readonly ReflogViewModel model;

    public ReflogWindow(ReflogViewModel model, IDialogService dialogs, IToastService toasts)
    {
        this.model = model;
        DataContext = model;
        InitializeComponent();
        dialogs.AttachHost(DialogHost);
        toasts.AttachHost(SnackbarHost);
    }

    /// <summary>The window key of a repository, so asking again brings the open window forward.</summary>
    public static string KeyFor(RepoContext repo)
    {
        return KeyPrefix + WorkspaceKeys.ForWorktree(repo.WorktreeRoot);
    }

    /// <summary>Opens the reflog window of the repository, or brings forward the one that is open.</summary>
    public static void Open(IWindowingService windows, RepoContext repo)
    {
        windows.OpenOrActivate<ReflogWindow>(KeyFor(repo), (window, provider) => window.Start(repo));
    }

    private void Start(RepoContext repo)
    {
        _ = model.ShowAsync(repo);
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange > 0 && e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - LoadMoreDistance)
        {
            model.LoadMoreCommand.Execute(null);
        }
    }

    private void OnRowRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemOf(e.OriginalSource) is { } item)
        {
            item.IsSelected = true;
        }
    }

    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;

        if (RowList.SelectedItem is not ReflogRowViewModel row)
        {
            return;
        }

        var menu = MenuBuilder.BuildContextMenu(model.BuildRowMenu(row));
        menu.PlacementTarget = RowList;
        menu.IsOpen = true;
    }

    private static ListBoxItem? ItemOf(object source)
    {
        var current = source as DependencyObject;

        while (current is not null and not ListBoxItem)
        {
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return current as ListBoxItem;
    }
}
