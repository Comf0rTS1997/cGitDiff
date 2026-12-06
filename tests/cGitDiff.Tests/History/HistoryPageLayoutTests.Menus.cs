using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryPageLayoutTests
{
    private const double PointerCursor = 10;
    private const double KeyboardCursor = -1;

    [Fact]
    public Task The_first_right_click_on_a_row_opens_the_commit_menu_without_assigning_one() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        var opened = new List<ContextMenu>();
        page.OpenMenu = opened.Add;
        await LayOutAsync(page);
        ListBoxItem item = RowContainer(page, 2);

        ContextMenuEventArgs pointer = OpeningEvent(item, PointerCursor);
        item.RaiseEvent(pointer);

        Assert.True(pointer.Handled);
        ContextMenu menu = Assert.Single(opened);
        Assert.Same(item, menu.PlacementTarget);
        Assert.Equal(PlacementMode.MousePoint, menu.Placement);
        Assert.Contains("Checkout", HeadersOf(menu));
        Assert.Null(item.ContextMenu);

        ContextMenuEventArgs keyboard = OpeningEvent(item, KeyboardCursor);
        item.RaiseEvent(keyboard);

        Assert.Equal(2, opened.Count);
        Assert.Equal(PlacementMode.Bottom, opened[1].Placement);
    });

    [Fact]
    public Task The_uncommitted_row_opens_no_menu_and_swallows_the_right_click() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Status.Changes = 2;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.LeadingRows == 1);
        var page = new HistoryPage { DataContext = host.Model };
        var opened = new List<ContextMenu>();
        page.OpenMenu = opened.Add;
        await LayOutAsync(page);
        ListBoxItem item = RowContainer(page, 0);

        ContextMenuEventArgs args = OpeningEvent(item, PointerCursor);
        item.RaiseEvent(args);

        Assert.True(args.Handled);
        Assert.Empty(opened);
    });

    [Fact]
    public Task The_first_right_click_on_a_pill_opens_the_ref_menu_of_that_pill_and_not_the_row_menu() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Refs.Refs = TagRefs();
        host.RefContributor.Items.Add(new MenuItemModel { Header = "Merge into current…", Group = "ref.integrate", Order = 20 });
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        var opened = new List<ContextMenu>();
        page.OpenMenu = opened.Add;
        await LayOutAsync(page);
        Border pill = PillBorder(RowContainer(page, 0));

        ContextMenuEventArgs args = OpeningEvent(pill, PointerCursor);
        pill.RaiseEvent(args);

        Assert.True(args.Handled);
        ContextMenu menu = Assert.Single(opened);
        Assert.Same(pill, menu.PlacementTarget);
        Assert.Equal(["Merge into current…"], HeadersOf(menu));
        Assert.Null(pill.ContextMenu);
    });

    [Fact]
    public Task A_pill_without_menu_items_leaves_the_right_click_to_the_row_menu() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Refs.Refs = TagRefs();
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        var opened = new List<ContextMenu>();
        page.OpenMenu = opened.Add;
        await LayOutAsync(page);
        Border pill = PillBorder(RowContainer(page, 0));

        pill.RaiseEvent(OpeningEvent(pill, PointerCursor));

        ContextMenu menu = Assert.Single(opened);
        Assert.Same(RowContainer(page, 0), menu.PlacementTarget);
        Assert.Contains("Checkout", HeadersOf(menu));
    });

    [Fact]
    public Task In_bisect_mode_the_pill_menu_opens_with_every_item_disabled_and_the_reason_as_its_tooltip() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Refs.Refs = TagRefs();
        host.RefContributor.Items.Add(new MenuItemModel { Header = "Merge into current…", Group = "ref.integrate", Order = 20 });
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Gate.SetMode(AppMode.Bisect);
        var page = new HistoryPage { DataContext = host.Model };
        var opened = new List<ContextMenu>();
        page.OpenMenu = opened.Add;
        await LayOutAsync(page);
        Border pill = PillBorder(RowContainer(page, 0));

        pill.RaiseEvent(OpeningEvent(pill, PointerCursor));

        ContextMenu menu = Assert.Single(opened);
        System.Windows.Controls.MenuItem entry = Assert.Single(menu.Items.OfType<System.Windows.Controls.MenuItem>());
        Assert.False(entry.IsEnabled);
        Assert.Equal(AppModeGate.BisectDisabledReason, entry.ToolTip);
    });

    [Fact]
    public Task Clicking_the_selected_row_again_after_closing_the_details_opens_them_again() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        var list = (ListBox)page.FindName("RowsList");
        list.SelectedIndex = 2;
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        host.Model.CloseDetails();
        Assert.False(host.Model.IsDetailsOpen);

        ListBoxItem item = RowContainer(page, 2);
        item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent, Source = item });

        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        Assert.True(host.Model.IsDetailsOpen);
    });

    private static RepoRefs TagRefs()
    {
        var head = HistoryTestGraph.IdOf("c0");
        var tag = new TagInfo("v1", head, head, false, string.Empty, DateTimeOffset.UnixEpoch);
        return new RepoRefs([], [], [tag], new RepoHeadInfo("main", head), null);
    }

    private static ListBoxItem RowContainer(HistoryPage page, int row)
    {
        var list = (ListBox)page.FindName("RowsList");
        return (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(row);
    }

    private static Border PillBorder(DependencyObject root)
    {
        return FindPillBorder(root) ?? throw new InvalidOperationException("The row shows no ref pill.");
    }

    private static Border? FindPillBorder(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is Border { DataContext: HistoryRefPill } border)
            {
                return border;
            }

            if (FindPillBorder(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    private static string[] HeadersOf(ContextMenu menu)
    {
        return menu.Items.OfType<System.Windows.Controls.MenuItem>().Select(entry => (string)entry.Header).ToArray();
    }

    private static ContextMenuEventArgs OpeningEvent(UIElement source, double cursor)
    {
        ConstructorInfo constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        var args = (ContextMenuEventArgs)constructor.Invoke([source, true, cursor, cursor]);
        args.RoutedEvent = ContextMenuService.ContextMenuOpeningEvent;
        return args;
    }
}
