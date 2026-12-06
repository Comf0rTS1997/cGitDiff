using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.FileTree;
using cGitDiff.Menus;

namespace cGitDiff.History;

/// <summary>The details pane view; it only opens the commit menu under the more button and the file menu on a right click, everything else binds to the view model.</summary>
public partial class HistoryDetailsPane : UserControl
{
    public HistoryDetailsPane()
    {
        InitializeComponent();
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not HistoryDetailsViewModel model)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(model.BuildMoreMenu());
        menu.PlacementTarget = MoreButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OnFileRightClick(object sender, MouseButtonEventArgs e)
    {
        if (FileItemOf(e.OriginalSource) is { DataContext: HistoryFileRow } item)
        {
            item.IsSelected = true;
        }
    }

    // A folder row has no file menu, so a right click on it must not open the menu of the file selected elsewhere.
    private void OnFileContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;

        if (DataContext is not HistoryDetailsViewModel model || FilesList.SelectedItem is not HistoryFileRow row || FileItemOf(e.OriginalSource)?.DataContext is FileTreeFolderRow)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(model.BuildFileMenu(row));

        if (menu.Items.Count == 0)
        {
            return;
        }

        menu.PlacementTarget = FilesList;
        menu.IsOpen = true;
    }

    private static ListBoxItem? FileItemOf(object source)
    {
        var current = source as DependencyObject;

        while (current is not null and not ListBoxItem)
        {
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return current as ListBoxItem;
    }
}
