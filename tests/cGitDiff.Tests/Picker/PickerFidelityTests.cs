using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Picker;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using cGitDiff.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Pickers;

/// <summary>Checks the picker views against the demo's numbers and tokens, laid out unshown.</summary>
[Collection(WpfCollection.Name)]
public sealed class PickerFidelityTests
{
    private const double LayoutWidth = 1000;
    private const double LayoutHeight = 900;
    private const double Tolerance = 0.5;
    private const double DialogSidePadding = 24;

    private readonly WpfAppFixture wpf;

    public PickerFidelityTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    private static T Resource<T>(string key)
    {
        return (T)Application.Current.Resources[key];
    }

    private static Color ColorOf(string key)
    {
        return Resource<SolidColorBrush>(key).Color;
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, element.DesiredSize.Width, element.DesiredSize.Height));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static List<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(All<T>(child));
        }

        return found;
    }

    private static string InlineTextOf(TextBlock block)
    {
        return new TextRange(block.ContentStart, block.ContentEnd).Text;
    }

    private static PickerFlyout DetachedFlyout(PickerViewModel picker)
    {
        var flyout = new PickerFlyout();
        BindingOperations.ClearBinding(flyout.FlyoutPopup, Popup.IsOpenProperty);
        flyout.FlyoutPopup.Child = null;
        flyout.FlyoutRoot.DataContext = picker;
        flyout.DataContext = picker;
        return flyout;
    }

    private static async Task<(PickerFlyout Flyout, BranchPickerViewModel Picker)> OpenBranchFlyoutAsync(PickerTestKit kit)
    {
        kit.Refs.Refs = PickerData.Refs(
            [PickerData.Local("main", "origin/main", 0, 0, null), PickerData.Local("feature/blame-view", "origin/feature/blame-view", 2, 0, null)],
            [PickerData.Remote("origin/main")],
            "main");
        var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);
        await LayOutAsync(flyout.FlyoutRoot);
        return (flyout, picker);
    }

    [Fact]
    public Task TheFlyoutSurface_UsesTheDemoTokens() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var root = flyout.FlyoutRoot;

        Assert.Equal(ColorOf("FlyoutBrush"), ((SolidColorBrush)root.Background).Color);
        Assert.Equal(ColorOf("StrokeBrush"), ((SolidColorBrush)root.BorderBrush).Color);
        Assert.Equal(Resource<CornerRadius>("R2Radius"), root.CornerRadius);
        Assert.Same(Resource<System.Windows.Media.Effects.Effect>("ShadowEffect"), root.Effect);
        Assert.Equal(Resource<double>("PickerFlyoutWidth"), root.Width);
        Assert.Equal(Resource<double>("PickerFlyoutHeight"), flyout.RowList.MaxHeight);
    });

    [Fact]
    public Task AllFlyoutText_InheritsTheThemeInk_NotTheSystemBlack() => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(ThemePreference.Dark);
        try
        {
            using var kit = new PickerTestKit();
            var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
            using var disposable = picker;

            var labels = All<PickerMiddleEllipsis>(flyout.FlyoutRoot).SelectMany(label => All<TextBlock>(label)).Where(block => InlineTextOf(block).Length > 0).ToList();

            Assert.Contains(labels, block => InlineTextOf(block) is "main" or "feature/blame-view");
            var ink = ColorOf("T1Brush");
            Assert.NotEqual(Colors.Black, ink);
            Assert.All(labels, block => Assert.Equal(ink, ((SolidColorBrush)block.GetValue(TextElement.ForegroundProperty)).Color));
            Assert.Equal(Resource<double>("FontSizeRow"), flyout.FlyoutRoot.GetValue(TextElement.FontSizeProperty));
        }
        finally
        {
            app.Provider.GetRequiredService<IThemeService>().SetPreference(ThemePreference.Light);
        }
    });

    [Fact]
    public Task TheStashDialogFileList_InheritsTheThemeInk_NotTheSystemBlack() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(ThemePreference.Dark);
        try
        {
            using var kit = new PickerTestKit();
            kit.Focus("repo");
            kit.Stashes.Entries.Add(PickerData.Stash(0, "one", "main"));
            kit.Stashes.Files.Add(new cGitDiff.Core.Diff.DiffFileChange("src/deep/a.cs", null, cGitDiff.Core.Diff.DiffFileChangeStatus.Added, false, null, null, 1, 0));
            var names = new List<TextBlock>();
            var contentWidth = 0.0;
            kit.Dialogs.CustomResult = false;
            kit.Dialogs.FillCustom = content =>
            {
                var view = new StashChangesDialogContent { DataContext = content };
                view.Measure(new Size(LayoutWidth * 2, LayoutHeight));
                view.Arrange(new Rect(0, 0, view.DesiredSize.Width, view.DesiredSize.Height));
                view.UpdateLayout();
                names.AddRange(All<TextBlock>(All<ListBox>(view).Single()).Where(block => block.Text == "a.cs"));
                contentWidth = view.ActualWidth;
            };

            kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[0]).GetAwaiter().GetResult();

            Assert.Equal(Resource<double>("StashChangesDialogContentWidth"), contentWidth, Tolerance);
            Assert.Equal(Resource<double>("DialogXWideWidth") - DialogSidePadding * 2, contentWidth, Tolerance);
            var name = Assert.Single(names);
            Assert.Equal(ColorOf("T1Brush"), ((SolidColorBrush)name.GetValue(TextElement.ForegroundProperty)).Color);
        }
        finally
        {
            app.Provider.GetRequiredService<IThemeService>().SetPreference(ThemePreference.Light);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task TheRows_Are32High_WithA10PixelPaddingAndA13PixelLabel() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var row = (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromIndex(0)!;
        var label = All<PickerMiddleEllipsis>(row).First();

        Assert.Equal(Resource<double>("ControlHeight"), row.ActualHeight, Tolerance);
        Assert.Equal(Resource<Thickness>("PickerRowPadding"), row.Padding);
        Assert.Equal(Resource<double>("FontSizeRow"), (double)label.GetValue(TextElement.FontSizeProperty));
    });

    [Fact]
    public Task TheCurrentRow_HasABoldLabelAndAnAccentBar_AndOthersDoNot() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var rows = flyout.RowList.Items.Cast<PickerItem>().Select(item => (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromItem(item)!).ToList();
        var current = rows.Single(row => ((PickerItem)row.DataContext).Row.IsCurrent);
        var other = rows.First(row => !((PickerItem)row.DataContext).Row.IsCurrent);

        Assert.Equal(Resource<FontWeight>("FontWeightStrong"), All<PickerMiddleEllipsis>(current).First().FontWeight);
        Assert.NotEqual(Resource<FontWeight>("FontWeightStrong"), All<PickerMiddleEllipsis>(other).First().FontWeight);
        var bar = All<Border>(current).First(border => border.Width == Resource<double>("PickerAccentBarWidth"));
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.Equal(ColorOf("AccentBrush"), ((SolidColorBrush)bar.Background).Color);
    });

    [Fact]
    public Task TheTabs_AreTheSegTray_WithTheSelectedSegmentCheckedInT1_AndTheOtherInT2() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var tabs = All<RadioButton>(flyout.FlyoutRoot).Where(button => button.Content is "Locals" or "Remotes").ToList();
        var locals = tabs.Single(button => Equals(button.Content, "Locals"));
        var remotes = tabs.Single(button => Equals(button.Content, "Remotes"));
        var tray = All<Border>(flyout.FlyoutRoot).Single(border => border.Style == Resource<Style>("SegContainerStyle"));

        Assert.All(tabs, tab => Assert.Same(Resource<Style>("SegRadioStyle"), tab.Style));
        Assert.All(tabs, tab => Assert.True(IsWithin(tab, tray)));
        Assert.True(locals.IsChecked);
        Assert.False(remotes.IsChecked);
        Assert.Equal(ColorOf("T1Brush"), ((SolidColorBrush)locals.Foreground).Color);
        Assert.Equal(ColorOf("T2Brush"), ((SolidColorBrush)remotes.Foreground).Color);
    });

    private static bool IsWithin(DependencyObject element, DependencyObject container)
    {
        for (var node = element; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, container))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public Task TheStashFlyout_HasNoPlusButton_AndItsFilterFillsTheRow_WhileTheBranchAndWorktreeFlyoutsKeepTheirs() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        kit.Focus("repo");
        using var stashes = kit.CreateStashPicker();
        using var branches = kit.CreateBranchPicker();
        using var worktrees = kit.CreateWorktreePicker();

        var stashFlyout = await OpenEmptyFlyoutAsync(stashes);
        var branchFlyout = await OpenEmptyFlyoutAsync(branches);
        var worktreeFlyout = await OpenEmptyFlyoutAsync(worktrees);

        Assert.Empty(ShownPlusButtons(stashFlyout));
        Assert.Equal(RowWidthOf(stashFlyout), stashFlyout.FilterBox.ActualWidth, Tolerance);
        Assert.Equal("New branch (Ctrl+Shift+N)", Assert.Single(ShownPlusButtons(branchFlyout)).ToolTip);
        Assert.Equal("Add worktree", Assert.Single(ShownPlusButtons(worktreeFlyout)).ToolTip);
        Assert.True(branchFlyout.FilterBox.ActualWidth < RowWidthOf(branchFlyout) - Resource<double>("ControlHeight"));
    });

    private static async Task<PickerFlyout> OpenEmptyFlyoutAsync(PickerViewModel picker)
    {
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);
        await LayOutAsync(flyout.FlyoutRoot);
        return flyout;
    }

    private static List<Wpf.Ui.Controls.Button> ShownPlusButtons(PickerFlyout flyout)
    {
        return All<Wpf.Ui.Controls.Button>(flyout.FlyoutRoot)
            .Where(button => button.Visibility == Visibility.Visible && button.Icon is Wpf.Ui.Controls.SymbolIcon { Symbol: Wpf.Ui.Controls.SymbolRegular.Add24 })
            .ToList();
    }

    private static double RowWidthOf(PickerFlyout flyout)
    {
        return ((FrameworkElement)flyout.FilterBox.Parent).ActualWidth;
    }

    [Fact]
    public Task ThePlusButtonIsAnIconButton_AndTheFilterIsThePalettesBareQueryBar() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var plus = All<Wpf.Ui.Controls.Button>(flyout.FlyoutRoot).First(button => button.ToolTip is "New branch (Ctrl+Shift+N)");

        Assert.Same(Resource<Style>("IbStyle"), plus.Style);
        Assert.Equal(Resource<double>("IconButtonSize"), plus.ActualWidth, Tolerance);
        Assert.Equal(Resource<double>("IconButtonSize"), plus.ActualHeight, Tolerance);
        Assert.Same(Resource<Style>("ShellBareInputStyle"), flyout.FilterBox.Style);
        Assert.Equal(Resource<Thickness>("PickerQueryPadding"), flyout.FilterBox.Padding);
        Assert.Equal(Resource<double>("PickerQueryHeight"), flyout.FilterBox.ActualHeight, Tolerance);
    });

    [Fact]
    public Task TheUpstreamDot_UsesTheDemoGreen_WithAFlyoutColouredRing() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var row = (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromIndex(0)!;
        var dot = All<Border>(row).First(border => border.Width == Resource<double>("PickerUpstreamDotSize"));

        Assert.Equal(ColorOf("AddMarkBrush"), ((SolidColorBrush)dot.Background).Color);
        Assert.Equal(ColorOf("FlyoutBrush"), ((SolidColorBrush)dot.BorderBrush).Color);
        Assert.Equal(Resource<Thickness>("PickerUpstreamRingThickness"), dot.BorderThickness);
    });

    [Fact]
    public Task TheRightHandColumn_IsDimT3AtNormalWeight() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        var (flyout, picker) = await OpenBranchFlyoutAsync(kit);
        using var disposable = picker;

        var row = (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromItem(flyout.RowList.Items.Cast<PickerItem>().First(item => item.Row.Id == "feature/blame-view"))!;
        var ahead = All<TextBlock>(row).First(block => block.Text.StartsWith('↑'));

        Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)ahead.Foreground).Color);
        Assert.Equal(FontWeights.Normal, ahead.FontWeight);
        Assert.Equal(Resource<double>("FontSizeCaption"), ahead.FontSize);
    });

    [Fact]
    public Task TheStatusButtons_DrawAT3ChevronAndTwelvePixelGlyphs() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", "origin/main", 3, 1, null)], [], "main");
        using var branches = kit.CreateBranchPicker();
        using var worktrees = kit.CreateWorktreePicker();
        kit.Focus("repo");
        await branches.ReloadAsync();
        var branchButton = new BranchPickerButton { DataContext = branches };
        var worktreeButton = new WorktreePickerButton { DataContext = worktrees };

        await LayOutAsync(branchButton);
        await LayOutAsync(worktreeButton);

        foreach (var button in new FrameworkElement[] { branchButton, worktreeButton })
        {
            var icons = All<Wpf.Ui.Controls.SymbolIcon>(button);
            var chevron = icons.Last();
            Assert.Equal(Wpf.Ui.Controls.SymbolRegular.ChevronUp12, chevron.Symbol);
            Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)chevron.Foreground).Color);
            Assert.Equal(Resource<double>("IconSizeSmall"), icons.First().FontSize, Tolerance);
        }

        Assert.Equal(Resource<double>("FontSizeCaption"), All<TextBlock>(branchButton).First(block => block.Text == branches.Label).FontSize);
        Assert.Equal(Resource<double>("FontSizeCaption"), All<TextBlock>(worktreeButton).First(block => block.Text == worktrees.Label).FontSize);
    });

    [Fact]
    public Task TheWorktreeBadge_IsTheNeutralDemoPill() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        using var worktrees = kit.CreateWorktreePicker();
        kit.Focus("repo");
        var button = new WorktreePickerButton { DataContext = worktrees };
        worktrees.BadgeCount = 2;

        await LayOutAsync(button);
        var badge = All<Border>(button).First(border => border.CornerRadius == Resource<CornerRadius>("RadiusPill"));

        Assert.Equal(ColorOf("SelBrush"), ((SolidColorBrush)badge.Background).Color);
        Assert.Equal(new Thickness(5, 0, 5, 0), badge.Padding);
        Assert.Equal(ColorOf("T2Brush"), ((SolidColorBrush)badge.GetValue(TextElement.ForegroundProperty)).Color);
        Assert.Equal(Resource<double>("FontSizeBadge"), (double)badge.GetValue(TextElement.FontSizeProperty));
        Assert.Equal(Visibility.Visible, badge.Visibility);
    });

    [Fact]
    public Task TheWorktreeExtraColumn_JoinsItsPiecesWithADot_AndOnlyTheStateIsWarning_AndAMissingFolderIsT3() => wpf.RunAsync(async () =>
    {
        var badges = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var badge in new[] { PickerBadge.OfText("feature"), PickerBadge.JoinedText("3 changed"), PickerBadge.JoinedWarning("merge"), PickerBadge.OfText("folder missing") })
        {
            badges.Children.Add(new ContentPresenter { Content = badge, ContentTemplate = Resource<DataTemplate>("PickerBadgeTemplate") });
        }

        await LayOutAsync(badges);
        var separators = All<TextBlock>(badges).Where(block => block.Text == PickerBadge.Separator).ToList();
        var shownSeparators = separators.Where(block => block.Visibility == Visibility.Visible).ToList();
        var texts = All<TextBlock>(badges).Where(block => block.Visibility == Visibility.Visible && block.Text.Length > 0 && block.Text != PickerBadge.Separator).ToDictionary(block => block.Text);
        var hosts = All<StackPanel>(badges).Where(host => host.Name == "BadgeHost").ToList();

        Assert.Equal(4, separators.Count);
        Assert.Equal(2, shownSeparators.Count);
        Assert.All(shownSeparators, block => Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)block.Foreground).Color));
        Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)texts["3 changed"].Foreground).Color);
        Assert.Equal(ColorOf("WarnBrush"), ((SolidColorBrush)texts["merge"].Foreground).Color);
        Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)texts["folder missing"].Foreground).Color);
        Assert.Equal(new Thickness(0), hosts[1].Margin);
        Assert.Equal(new Thickness(0), hosts[2].Margin);
        Assert.NotEqual(new Thickness(0), hosts[0].Margin);
    });

    [Fact]
    public Task TheStashBadge_IsATwelvePixelT3Pill_OnA28By24Button() => wpf.RunAsync(async () =>
    {
        using var kit = new PickerTestKit();
        kit.Stashes.Entries.Add(PickerData.Stash(0, "one", "main"));
        using var stashes = kit.CreateStashPicker();
        kit.Focus("repo");
        await stashes.ReloadAsync();
        var button = new StashPickerButton { DataContext = stashes };

        await LayOutAsync(button);
        var toggle = button.ToggleButton;
        var badge = All<Border>(button).First(border => border.CornerRadius == Resource<CornerRadius>("StashBadgeRadius"));

        Assert.Equal(Resource<double>("IconButtonSize"), toggle.ActualWidth, Tolerance);
        Assert.Equal(Resource<double>("StatusButtonHeight"), toggle.ActualHeight, Tolerance);
        Assert.Equal(Resource<double>("StashBadgeSize"), badge.ActualHeight, Tolerance);
        Assert.Equal(ColorOf("T3Brush"), ((SolidColorBrush)badge.Background).Color);
        var count = All<TextBlock>(badge).Single();
        Assert.Equal(ColorOf("CardSolidBrush"), ((SolidColorBrush)count.Foreground).Color);
        Assert.Equal(Resource<double>("StashBadgeFontSize"), count.FontSize);
    });
}
