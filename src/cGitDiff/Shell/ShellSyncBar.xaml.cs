using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using cGitDiff.Menus;

namespace cGitDiff.Shell;

/// <summary>The Fetch, Pull and Push buttons; the chevrons open the option menus the view model describes.</summary>
public partial class ShellSyncBar : UserControl
{
    public ShellSyncBar()
    {
        InitializeComponent();
    }

    private void OnPullMenuClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellSyncViewModel viewModel)
        {
            ShowMenu(PullMenuButton, viewModel.BuildPullMenu());
        }
    }

    private void OnPushMenuClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellSyncViewModel viewModel)
        {
            ShowMenu(PushMenuButton, viewModel.BuildPushMenu());
        }
    }

    private static void ShowMenu(FrameworkElement target, IReadOnlyList<MenuItemModel> items)
    {
        var menu = MenuBuilder.BuildContextMenu(items);
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
