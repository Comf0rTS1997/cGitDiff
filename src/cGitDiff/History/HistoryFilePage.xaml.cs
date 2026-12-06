using System.Windows.Controls;
using cGitDiff.Menus;

namespace cGitDiff.History;

/// <summary>The file history page view; it only builds the menu of a row when it opens, everything else binds.</summary>
public partial class HistoryFilePage : UserControl
{
    public HistoryFilePage()
    {
        InitializeComponent();
    }

    private void OnRowContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: HistoryFileCommitRow row } item && DataContext is HistoryFilePageViewModel model)
        {
            item.ContextMenu = MenuBuilder.BuildContextMenu(model.BuildRowMenu(row));
        }
    }
}
