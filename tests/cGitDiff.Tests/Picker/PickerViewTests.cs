using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Picker;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

/// <summary>Lays out the flyout content and the buttons with real view models, never opening a popup on screen.</summary>
[Collection(WpfCollection.Name)]
public sealed class PickerViewTests
{
    private const double LayoutWidth = 360;
    private const double LayoutHeight = 900;
    private const int BranchCount = 2000;

    private readonly WpfAppFixture wpf;

    public PickerViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    private static async Task LayOutAsync(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, LayoutHeight));
        element.Arrange(new Rect(0, 0, width, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static T? FindDescendant<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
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

    [Fact]
    public Task TheFlyoutContent_BindsToABranchPicker_AndVirtualizesItsRows() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs(Enumerable.Range(0, BranchCount).Select(number => PickerData.Local($"feature/branch-{number:D4}")).ToList(), [], "feature/branch-0003");
        using var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);

        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        var realized = Enumerable.Range(0, BranchCount).Count(index => flyout.RowList.ItemContainerGenerator.ContainerFromIndex(index) is not null);
        Assert.InRange(realized, 1, BranchCount / 10);
        Assert.Equal(BranchCount, flyout.RowList.Items.Count);
        Assert.Same(picker.SelectedItem, flyout.RowList.SelectedItem);
        var first = (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromIndex(0)!;
        var label = FindDescendant<PickerMiddleEllipsis>(first);
        Assert.NotNull(label);
        Assert.Equal("feature/branch-0000", label.Text);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TypingInTheFilter_UpdatesTheListThroughTheBinding() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main"), PickerData.Local("feature/x"), PickerData.Local("feature/y")], [], "main");
        using var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);
        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        flyout.FilterBox.Text = "feature";
        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        Assert.Equal("feature", picker.Filter);
        Assert.Equal(2, flyout.RowList.Items.Count);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheEmptyList_ShowsTheMessage() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        using var picker = kit.CreateStashPicker();
        kit.Focus("repo");
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);

        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        Assert.True(picker.IsEmpty);
        Assert.Contains("No stashes", picker.EmptyMessage, StringComparison.Ordinal);
        Assert.Contains("Stash all", picker.EmptyMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("+", picker.EmptyMessage, StringComparison.Ordinal);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheBranchTabs_RenderOnlyForThePickerThatHasThem() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        using var branches = kit.CreateBranchPicker();
        using var stashes = kit.CreateStashPicker();

        Assert.True(branches.HasTabs);
        Assert.False(stashes.HasTabs);
        var flyout = DetachedFlyout(branches);
        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheThreeButtons_LayOutWithRealViewModels_WithoutBindingErrors() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", "origin/main", 3, 1, null)], [], "main");
        kit.Stashes.Entries.Add(PickerData.Stash(0, "one", "main"));
        using var branches = kit.CreateBranchPicker();
        using var worktrees = kit.CreateWorktreePicker();
        using var stashes = kit.CreateStashPicker();
        kit.Focus("repo");
        await branches.ReloadAsync();
        await stashes.ReloadAsync();

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new WorktreePickerButton { DataContext = worktrees });
        panel.Children.Add(new BranchPickerButton { DataContext = branches });
        panel.Children.Add(new StashPickerButton { DataContext = stashes });
        await LayOutAsync(panel, LayoutWidth * 3);

        Assert.True(panel.ActualWidth > 0);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheBranchButton_ShowsTheUpstreamAndAheadBehind_ThenNoUpstream_InsideItself() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", "origin/main", 3, 1, null), PickerData.Local("feature/x"), PickerData.Local("gone-up", "origin/gone-up", 0, 0, null, true)], [], "main");
        using var branches = kit.CreateBranchPicker();
        kit.Focus("repo");
        await branches.ReloadAsync();
        var button = new BranchPickerButton { DataContext = branches };

        await LayOutAsync(button, LayoutWidth * 3);
        var tracked = VisibleTextsOf(button);

        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", "origin/main", 3, 1, null), PickerData.Local("feature/x"), PickerData.Local("gone-up", "origin/gone-up", 0, 0, null, true)], [], "feature/x");
        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await branches.ReloadAsync();
        await LayOutAsync(button, LayoutWidth * 3);
        var unpublished = VisibleTextsOf(button);

        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main"), PickerData.Local("gone-up", "origin/gone-up", 0, 0, null, true)], [], "gone-up");
        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await branches.ReloadAsync();
        await LayOutAsync(button, LayoutWidth * 3);
        var gone = VisibleTextsOf(button);

        Assert.Equal(["main", "origin/main", "\u21913 \u21931"], tracked);
        Assert.Equal(["feature/x", "no upstream"], unpublished);
        Assert.Equal(["gone-up", "origin/gone-up (gone)"], gone);
        Assert.Empty(trace.Messages);
    });

    private static List<string> VisibleTextsOf(UIElement root)
    {
        var texts = new List<string>();
        foreach (var block in AllOf<TextBlock>(root))
        {
            if (block.Text.Length > 0 && !IsGlyph(block.Text) && block.Visibility == Visibility.Visible && IsShown(block, root))
            {
                texts.Add(block.Text);
            }
        }

        return texts;
    }

    private static bool IsGlyph(string text)
    {
        return text.All(character => char.GetUnicodeCategory(character) == UnicodeCategory.PrivateUse);
    }

    private static List<T> AllOf<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        CollectAll(root, found, _ => true);
        return found;
    }

    private static bool IsShown(UIElement element, UIElement root)
    {
        for (DependencyObject? node = element; node is not null && !ReferenceEquals(node, root); node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    [Fact]
    public Task TheTabButtons_NeverTakeFocusFromTheFilter() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main")], [PickerData.Remote("origin/main")], "main");
        using var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);
        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        var tabs = new List<RadioButton>();
        CollectAll(flyout.FlyoutRoot, tabs, button => button.Content is "Locals" or "Remotes");

        Assert.Equal(2, tabs.Count);
        Assert.All(tabs, tab => Assert.False(tab.Focusable));
        Assert.True(flyout.FilterBox.Focusable);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheRowIconLabelAndBadges_LetTheMouseThroughToTheRow_SoItsMenuOpensFromAnywhere() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", "origin/main", 3, 1, null)], [], "main");
        using var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var flyout = DetachedFlyout(picker);
        await LayOutAsync(flyout.FlyoutRoot, LayoutWidth);

        var label = FindDescendant<PickerMiddleEllipsis>(flyout.RowList, candidate => candidate.Text == "main");
        Assert.NotNull(label);
        var row = Assert.IsType<Grid>(VisualTreeHelper.GetParent(label));
        var container = (ListViewItem)flyout.RowList.ItemContainerGenerator.ContainerFromIndex(0)!;
        var parts = row.Children.OfType<FrameworkElement>().ToList();

        Assert.Equal(3, parts.Count);
        Assert.All(parts, part => Assert.True(part.ActualWidth > 0 && part.ActualHeight > 0));
        Assert.All(parts, part => Assert.Same(row, MouseHitAtCenterOf(part, container)));
        Assert.Empty(trace.Messages);
    });

    /// <summary>Hit tests like the mouse does but off screen, where InputHitTest finds nothing because nothing reports IsVisible.</summary>
    private static DependencyObject? MouseHitAtCenterOf(FrameworkElement part, UIElement root)
    {
        var center = part.TranslatePoint(new Point(part.ActualWidth / 2, part.ActualHeight / 2), root);
        DependencyObject? hit = null;
        VisualTreeHelper.HitTest(
            root,
            candidate => candidate is UIElement { IsHitTestVisible: false } ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
            result =>
            {
                hit = result.VisualHit;
                return HitTestResultBehavior.Stop;
            },
            new PointHitTestParameters(center));
        return hit;
    }

    [Theory]
    [InlineData(PickerFlyoutAlignment.Left)]
    [InlineData(PickerFlyoutAlignment.Right)]
    public Task TheFlyout_OpensAboveItsButton_WithItsCardOnTheButtonsEdge_InDeviceIndependentUnits(PickerFlyoutAlignment alignment) => wpf.RunAsync(() =>
    {
        const double buttonWidth = 160;
        const double buttonHeight = 24;
        const double cardGap = 4;
        var button = new Border { Width = buttonWidth, Height = buttonHeight };
        button.Measure(new Size(buttonWidth, buttonHeight));
        button.Arrange(new Rect(0, 0, buttonWidth, buttonHeight));
        var flyout = new PickerFlyout { PlacementTarget = button, Alignment = alignment };

        flyout.AlignWithTarget();

        var bleed = flyout.FlyoutRoot.Margin;
        var cardLeft = flyout.FlyoutPopup.HorizontalOffset + bleed.Left;
        Assert.Equal(PlacementMode.Top, flyout.FlyoutPopup.Placement);
        Assert.Equal(-cardGap, flyout.FlyoutPopup.VerticalOffset - bleed.Bottom);
        Assert.Equal(alignment == PickerFlyoutAlignment.Left ? 0 : buttonWidth, alignment == PickerFlyoutAlignment.Left ? cardLeft : cardLeft + flyout.FlyoutRoot.Width);
    });

    private static void CollectAll<T>(DependencyObject root, List<T> found, Func<T, bool> matches)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match && matches(match))
            {
                found.Add(match);
            }

            CollectAll(child, found, matches);
        }
    }

    [Fact]
    public Task TheStashCount_IsACornerBadgeOnTheIcon_AndAbsentWhenThereAreNoStashes() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var kit = new PickerTestKit();
        kit.Stashes.Entries.Add(PickerData.Stash(0, "one", "main"));
        kit.Stashes.Entries.Add(PickerData.Stash(1, "two", "main"));
        using var stashes = kit.CreateStashPicker();
        kit.Focus("repo");
        await stashes.ReloadAsync();
        var button = new StashPickerButton { DataContext = stashes };

        await LayOutAsync(button, LayoutWidth);
        var badge = BadgeOf(button, "2");
        var iconCenter = new Point(button.ToggleButton.ActualWidth / 2, button.ToggleButton.ActualHeight / 2);
        var badgeCenter = badge.TranslatePoint(new Point(badge.ActualWidth / 2, badge.ActualHeight / 2), button.ToggleButton);

        Assert.False(IsInside(badge, button.ToggleButton));
        Assert.False(badge.IsHitTestVisible);
        Assert.Equal(Visibility.Visible, badge.Visibility);
        Assert.True(badgeCenter.X > iconCenter.X && badgeCenter.Y < iconCenter.Y, "The badge sits in the upper right corner of the button.");

        kit.Stashes.Entries.Clear();
        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await stashes.ReloadAsync();
        await LayOutAsync(button, LayoutWidth);

        Assert.Equal(Visibility.Collapsed, badge.Visibility);
        Assert.Empty(trace.Messages);
    });

    private static Border BadgeOf(DependencyObject root, string text)
    {
        var block = FindDescendant<TextBlock>(root, candidate => candidate.Text == text);
        Assert.NotNull(block);
        return Assert.IsType<Border>(VisualTreeHelper.GetParent(block));
    }

    private static bool IsInside(DependencyObject node, DependencyObject container)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, container))
            {
                return true;
            }
        }

        return false;
    }

    private static T? FindDescendant<T>(DependencyObject root, Func<T, bool> matches)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match && matches(match))
            {
                return match;
            }

            if (FindDescendant(child, matches) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    [Fact]
    public Task TheMiddleEllipsis_SplitsTheTail_AndBoldsTheMatch() => wpf.RunAsync(() =>
    {
        var label = new PickerMiddleEllipsis
        {
            Text = "feature/some-very-long-branch-name-with-a-distinct-tail",
            MatchStart = 8,
            MatchLength = 4,
        };

        var head = label.HeadText.Inlines.OfType<Run>().ToList();
        var tail = label.TailText.Inlines.OfType<Run>().ToList();

        Assert.Equal("feature/", head[0].Text);
        Assert.Equal("some", head[1].Text);
        Assert.Equal(FontWeights.Bold, head[1].FontWeight);
        Assert.Equal(PickerLabelSplitter.TailLength, tail.Sum(run => run.Text.Length));
    });

    [Fact]
    public Task TheMiddleEllipsis_ShrinksTheHead_AndNeverTheTail() => wpf.RunAsync(() =>
    {
        var label = new PickerMiddleEllipsis { Text = new string('a', 40) + "-the-tail-stays-whole" };
        label.Measure(new Size(double.PositiveInfinity, LayoutHeight));
        var natural = label.DesiredSize.Width;

        label.Measure(new Size(natural / 2, LayoutHeight));
        label.Arrange(new Rect(0, 0, natural / 2, LayoutHeight));

        Assert.True(label.TailText.ActualWidth > 0);
        Assert.True(label.HeadText.ActualWidth < natural);
        Assert.True(label.DesiredSize.Width <= natural / 2 + 1);
    });
}
