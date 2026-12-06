using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using cGitDiff.Menus;
using Wpf.Ui.Controls;
using MenuItem = Wpf.Ui.Controls.MenuItem;

namespace cGitDiff.Tests.App;

[Collection(WpfCollection.Name)]
public sealed class MenuTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public MenuTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public void Merge_GroupsByGroup_OrdersWithinAndAcrossGroups_AndSeparatesGroups()
    {
        MenuItemModel[] items =
        [
            new() { Header = "z2", Group = "late", Order = 200 },
            new() { Header = "a2", Group = "early", Order = 10 },
            new() { Header = "a1", Group = "early", Order = 5 },
            new() { Header = "z1", Group = "late", Order = 100 },
        ];

        var merged = MenuMerger.Merge(items);

        Assert.Equal(["a1", "a2", string.Empty, "z1", "z2"], merged.Select(item => item.Header));
        Assert.True(merged[2].IsSeparator);
    }

    [Fact]
    public void Merge_DropsContributedSeparators_AndKeepsOneGroupWithoutASeparator()
    {
        var merged = MenuMerger.Merge([MenuItemModel.Separator(), new MenuItemModel { Header = "only", Group = "g" }]);

        Assert.Equal("only", Assert.Single(merged).Header);
    }

    [Fact]
    public Task Build_MakesEntriesWithIconShortcutCommandAndChecks() => wpf.RunAsync(() =>
    {
        var command = new CountingCommand();
        var menu = MenuBuilder.BuildContextMenu(
        [
            new MenuItemModel { Header = "Open...", Icon = SymbolRegular.FolderOpen24, ShortcutText = "Ctrl+O", Command = command, CommandParameter = "p" },
            new MenuItemModel { Header = "Light", IsChecked = true, RadioGroup = "Theme" },
        ]);

        var open = Assert.IsType<MenuItem>(menu.Items[0]);
        Assert.Equal("Open...", open.Header);
        Assert.Equal("Ctrl+O", open.InputGestureText);
        Assert.Same(command, open.Command);
        Assert.Equal("p", open.CommandParameter);
        Assert.IsType<SymbolIcon>(open.Icon);
        Assert.True(Assert.IsType<MenuItem>(menu.Items[1]).IsChecked);
    });

    [Fact]
    public Task Build_AHeading_WearsTheSharedHeaderStyle_SoItTakesNeitherMouseNorKeyboard() => wpf.RunAsync(() =>
    {
        var menu = MenuBuilder.BuildContextMenu([MenuItemModel.Heading("Repository"), new MenuItemModel { Header = "Open" }]);

        var heading = Assert.IsType<MenuItem>(menu.Items[0]);
        Assert.Equal("Repository", heading.Header);
        Assert.Same(Application.Current.FindResource("MenuHeaderStyle"), heading.Style);
        Assert.False(heading.IsEnabled);
        Assert.False(heading.IsHitTestVisible);
        Assert.True(Assert.IsType<MenuItem>(menu.Items[1]).IsEnabled);
    });

    [Fact]
    public Task Build_ASecondaryText_FollowsTheHeaderAsADimRun() => wpf.RunAsync(() =>
    {
        var menu = MenuBuilder.BuildContextMenu([new MenuItemModel { Header = "my_repo", SecondaryText = @"C:\work\my_repo" }]);

        var text = Assert.IsType<System.Windows.Controls.TextBlock>(Assert.IsType<MenuItem>(menu.Items[0]).Header);
        Assert.Equal(@"my_repo · C:\work\my_repo", string.Concat(text.Inlines.OfType<Run>().Select(run => run.Text)));
        var secondary = text.Inlines.OfType<Run>().Last();
        Assert.Equal(((SolidColorBrush)Application.Current.FindResource("T3Brush")).Color, ((SolidColorBrush)secondary.Foreground).Color);
    });

    [Fact]
    public Task Build_EscapesUnderscoresSoNamesAreNotReadAsAccessKeys() => wpf.RunAsync(() =>
    {
        var menu = MenuBuilder.BuildContextMenu([new MenuItemModel { Header = "feature_x" }]);

        Assert.Equal("feature__x", Assert.IsType<MenuItem>(menu.Items[0]).Header);
    });

    [Fact]
    public Task Build_ADisabledEntry_ShowsItsReasonAsATooltipEvenWhenDisabled() => wpf.RunAsync(() =>
    {
        var menu = MenuBuilder.BuildContextMenu([new MenuItemModel { Header = "Fetch", IsEnabled = false, DisabledReason = "Not available in bisect mode" }]);

        var item = Assert.IsType<MenuItem>(menu.Items[0]);
        Assert.False(item.IsEnabled);
        Assert.Equal("Not available in bisect mode", item.ToolTip);
        Assert.True(ToolTipService.GetShowOnDisabled(item));
    });

    [Fact]
    public Task Build_ChildrenBecomeASubmenu_AndSeparatorsAreTrimmed() => wpf.RunAsync(() =>
    {
        var menu = MenuBuilder.BuildContextMenu(
        [
            MenuItemModel.Separator(),
            MenuItemModel.Submenu("Reset", [new MenuItemModel { Header = "Soft" }, MenuItemModel.Separator(), MenuItemModel.Separator(), new MenuItemModel { Header = "Hard", IsDanger = true }]),
            MenuItemModel.Separator(),
        ]);

        var reset = Assert.IsType<MenuItem>(Assert.Single(menu.Items));
        Assert.Equal(3, reset.Items.Count);
        Assert.IsType<Separator>(reset.Items[1]);
        var hard = Assert.IsType<MenuItem>(reset.Items[2]);
        Assert.Same(Application.Current.Resources["DangerBrush"], hard.Foreground);
    });
}