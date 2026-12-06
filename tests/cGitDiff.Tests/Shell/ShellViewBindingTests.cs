using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.About;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Welcome;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Shell;

/// <summary>Lays out the shell views with real view models holding data, unshown, and fails on any binding or resource warning.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellViewBindingTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public ShellViewBindingTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static GitCommandLogEntry Entry(string command, GitRunState state)
    {
        return new GitCommandLogEntry(0, DateTimeOffset.Now, @"C:\repo", command.Split(' '), GitAccess.Read, 0, TimeSpan.FromMilliseconds(5), "out", false, state == GitRunState.Failed ? "fatal" : string.Empty, state);
    }

    [Fact]
    public Task TheCommandBar_RendersTheSyncButtons_ThroughTheirDataTemplate() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 2, 3) with { ChangeCount = 5 });
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar);

        Assert.NotNull(FindDescendant<ShellSyncBar>(bar));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheMenuButton_IsTheRightmostControlOfTheCommandBar_BehindASeparator() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar);

        var menu = bar.MenuAnchor;
        var menuLeft = Left(menu, bar);
        var sync = FindDescendant<ShellSyncBar>(bar)!;
        var separator = FindSeparatorBefore(menu);
        Assert.True(menuLeft >= Left(sync, bar) + sync.ActualWidth, "The menu button sits right of the sync buttons.");
        Assert.True(Left(menu, bar) + menu.ActualWidth <= bar.ActualWidth, "The menu button is inside the bar.");
        Assert.True(Left(separator, bar) + separator.ActualWidth <= menuLeft, "The separator is directly left of the menu button.");
        Assert.True(Left(separator, bar) >= Left(sync, bar) + sync.ActualWidth, "The separator is right of the sync buttons.");
    });

    [Fact]
    public Task AChevronThatIsOff_StillShowsItsReasonAsATooltip() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellSyncBar { DataContext = host.Sync };

        await LayOutAsync(bar);

        var pull = Assert.IsType<Wpf.Ui.Controls.Button>(bar.FindName("PullMenuButton"));
        var push = Assert.IsType<Wpf.Ui.Controls.Button>(bar.FindName("PushMenuButton"));
        Assert.False(pull.IsEnabled);
        Assert.True(ToolTipService.GetShowOnDisabled(pull));
        Assert.True(ToolTipService.GetShowOnDisabled(push));
        Assert.Contains("Open a repository first", Assert.IsType<string>(pull.ToolTip));
        Assert.Contains("Open a repository first", Assert.IsType<string>(push.ToolTip));
    });

    [Fact]
    public Task WithoutARepository_TheBarOffersOpenCloneAndInit_InsteadOfTheViewsAndTheSyncButtons() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar);

        Assert.Equal(Visibility.Visible, SlotOf(Button(bar, "OpenRepositoryButton")).Visibility);
        Assert.Equal(Visibility.Visible, SlotOf(Button(bar, "CloneRepositoryButton")).Visibility);
        Assert.Equal(Visibility.Visible, SlotOf(Button(bar, "InitRepositoryButton")).Visibility);
        Assert.Equal(Visibility.Collapsed, SlotOf(Button(bar, "ChangesButton")).Visibility);
        Assert.Equal(Visibility.Collapsed, SlotOf(Button(bar, "HistoryButton")).Visibility);
        Assert.Equal(Visibility.Collapsed, Assert.IsType<ContentControl>(bar.FindName("SyncSlot")).Visibility);

        host.Workspace.Focus(ShellSnapshots.Repo);
        await LayOutAsync(bar);

        Assert.Equal(Visibility.Collapsed, SlotOf(Button(bar, "OpenRepositoryButton")).Visibility);
        Assert.Equal(Visibility.Visible, SlotOf(Button(bar, "ChangesButton")).Visibility);
        Assert.Equal(Visibility.Visible, Assert.IsType<ContentControl>(bar.FindName("SyncSlot")).Visibility);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheGitLogDrawer_IsACard_ThatShowsAnEmptyHint_ThenTheRowsWithTheirOutput() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.GitLog.IsOpen = true;
        var drawer = new ShellGitLog { DataContext = host.GitLog };

        await LayOutAsync(drawer);

        var card = Assert.IsType<Border>(drawer.Content);
        Assert.Equal(new CornerRadius(8), card.CornerRadius);
        Assert.Equal(new Thickness(1), card.BorderThickness);
        var hint = FindDescendants<TextBlock>(drawer).Single(text => text.Text.StartsWith("No commands yet", StringComparison.Ordinal));
        Assert.True(Shown(hint));

        host.Log.Add(Entry("status --short", GitRunState.Succeeded));
        await LayOutAsync(drawer);

        Assert.False(Shown(hint));
        Assert.Contains(FindDescendants<TextBox>(drawer), box => box.IsReadOnly && Shown(box) && box.Text == "out");
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task ThePageSitsOnACardInTheShellWindow() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            var card = Assert.IsType<Border>(window.FindName("PageCard"));

            Assert.Equal(new CornerRadius(8), card.CornerRadius);
            Assert.Equal(new Thickness(1), card.BorderThickness);
            Assert.Equal(new Thickness(8, 0, 8, 0), card.Margin);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TheChangesBadge_IsNeutral_AndTurnsToAWarningWhileFilesAreInConflict() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { ChangeCount = 3 });
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        await LayOutAsync(bar);
        var badge = Assert.IsType<Border>(FindDescendants<TextBlock>(bar).Single(text => text.Text == "3").Parent);

        Assert.Equal(BrushColor("SelBrush"), ((SolidColorBrush)badge.Background).Color);

        host.Monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Merge, 1, 1, "a.txt") with { ChangeCount = 3 });
        await LayOutAsync(bar);

        Assert.Equal(BrushColor("WarnBrush"), ((SolidColorBrush)badge.Background).Color);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheViewTabs_ReadSecondaryUntilTheyAreActive() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar);

        var changes = FindDescendants<TextBlock>(bar).Single(text => text.Text == "Changes");
        var history = FindDescendants<TextBlock>(bar).Single(text => text.Text == "History");
        Assert.Equal(BrushColor("T2Brush"), ((SolidColorBrush)changes.Foreground).Color);
        Assert.Equal(BrushColor("T1Brush"), ((SolidColorBrush)history.Foreground).Color);
    });

    [Fact]
    public Task TheModeStripBleedsToTheWindowEdge_BySheddingTheStatusBarPadding() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellStatusBar { DataContext = host.StatusBar };

        await LayOutAsync(bar);

        var host2 = Assert.IsType<ContentControl>(bar.FindName("ModeStripHost"));
        var padding = (Thickness)Application.Current.FindResource("StatusBarPadding");
        Assert.Equal(-padding.Left, host2.Margin.Left);
        Assert.Equal(HorizontalAlignment.Stretch, host2.HorizontalContentAlignment);
    });

    [Fact]
    public Task TheGitLogRows_TakeTheirHeightAndPaddingFromTheCodeRows_ThroughTheScopedKeys() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Log.Add(Entry("status --short", GitRunState.Succeeded));
        host.GitLog.IsOpen = true;
        var drawer = new ShellGitLog { DataContext = host.GitLog };

        await LayOutAsync(drawer);

        var row = FindDescendants<ListBoxItem>(drawer).First();
        Assert.Equal((double)Application.Current.FindResource("CodeRowHeight"), row.MinHeight);
        Assert.Equal(new Thickness(0), row.Padding);
    });

    [Fact]
    public Task ThePaletteSurface_IsAFlyoutWithTheDialogShadow_AndItsRowsAreTheShortcutKeycapRows() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        var launcher = new PaletteLauncher();
        var command = new PaletteCommand("a.one", "Open repository", "Repository", new CountingCommand(), true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.OpenRepository) };
        var palette = new PaletteViewModel(launcher, new PaletteCommandRegistry([new FakePaletteSource(command)]), host.Gate, host.Workspace, new PaletteGoToIndex(host.Workspace, host.GitClient, null!), new FakeLogService(), new FakeNavigator(), host.Settings.Store);
        var overlay = new PaletteOverlay { DataContext = palette };
        launcher.Open(PaletteMode.Commands);

        await LayOutAsync(overlay);

        var surface = FindDescendants<Border>(overlay).First(border => border.Effect is not null);
        Assert.Same(Application.Current.FindResource("ShadowDlgEffect"), surface.Effect);
        Assert.Equal(BrushColor("FlyoutBrush"), ((SolidColorBrush)surface.Background).Color);
        var row = FindDescendants<ListBoxItem>(overlay).First();
        Assert.Equal((double)Application.Current.FindResource("PaletteRowHeight"), row.MinHeight);
        var keycap = FindDescendants<TextBlock>(overlay).Single(text => text.Text == "Ctrl+O");
        Assert.Equal(new Thickness(1, 1, 1, 2), ((Border)keycap.Parent).BorderThickness);
        var query = Assert.IsType<Wpf.Ui.Controls.TextBox>(overlay.FindName("QueryBox"));
        Assert.Same(Application.Current.FindResource("ShellBareInputStyle"), query.Style);
        query.Text = ">pull";
        await LayOutAsync(overlay);
        query.ApplyTemplate();
        Assert.NotNull(query.Template.FindName("Placeholder", query));
        Assert.Null(query.Template.FindName("PART_ClearButton", query));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheShellWindow_HasNoMenuButtonInItsTitleBar() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            var titleBar = Assert.IsType<Wpf.Ui.Controls.TitleBar>(window.FindName("TitleBar"));

            Assert.Null(titleBar.TrailingContent);
            Assert.NotNull(Assert.IsType<ShellCommandBar>(window.FindName("CommandBar")).MenuAnchor);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TheCancelButtonOfARunningOperation_IsOffWithTheReason_WhenAStepCannotBeStopped() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        var release = new TaskCompletionSource();
        OperationState? state = null;
        var run = host.StatusBar.Runner.RunAsync(new OperationRequest<bool>("Pull", async (_, _) =>
        {
            await release.Task;
            return true;
        }, RepoChangeFlags.None)
        { Started = started => state = started });
        var bar = new ShellStatusBar { DataContext = host.StatusBar };
        await LayOutAsync(bar);
        var cancel = Assert.IsType<Wpf.Ui.Controls.Button>(bar.FindName("CancelButton"));
        Assert.True(cancel.IsEnabled);

        state!.SetCancelDisabledReason("The fetched commits are being merged.");
        await LayOutAsync(bar);

        Assert.False(cancel.IsEnabled);
        Assert.True(ToolTipService.GetShowOnDisabled(cancel));
        Assert.Equal("The fetched commits are being merged.", cancel.ToolTip);
        release.SetResult();
        await run;
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task WithoutARepository_TheStashButtonIsHidden_AndAppearsWithOne() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellStatusBar { DataContext = host.StatusBar };
        await LayOutAsync(bar);
        var stash = FindDescendant<cGitDiff.Stash.StashPickerButton>(bar)!;
        Assert.Equal(Visibility.Collapsed, stash.Visibility);

        host.Workspace.Focus(ShellSnapshots.Repo);
        await LayOutAsync(bar);

        Assert.Equal(Visibility.Visible, stash.Visibility);
    });

    private const string LongSubject = "Keep the original export failure when the failover request also fails and say which request it was";

    private static async Task<(ShellTestHost Host, ShellStatusBar Bar)> StatusBarWithHeadAsync(string subject)
    {
        var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { Head = ShellSnapshots.Header(subject) });
        var bar = new ShellStatusBar { DataContext = host.StatusBar };
        await LayOutAsync(bar);
        return (host, bar);
    }

    [Fact]
    public Task ALongHeadSubject_IsTrimmedWithAnEllipsisAtTheCap_AndTheShaAndMetaStay() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await StatusBarWithHeadAsync(LongSubject);
        using var owner = host;

        var subject = FindDescendants<TextBlock>(bar).Single(text => text.Text == LongSubject);
        var cap = (double)Application.Current.FindResource("StatusHeadSubjectMaxWidth");
        Assert.Equal(cap, subject.MaxWidth);
        Assert.Equal(TextTrimming.CharacterEllipsis, subject.TextTrimming);
        Assert.InRange(subject.ActualWidth, cap - 20, cap);
        Assert.Contains(FindDescendants<TextBlock>(bar), text => text.Text == host.StatusBar.HeadShortId && text.ActualWidth > 0);
        Assert.Contains(FindDescendants<TextBlock>(bar), text => text.Text == host.StatusBar.HeadMeta && text.ActualWidth > 0);
    });

    [Fact]
    public Task AShortHeadSubject_IsShownWhole_UnderTheCap() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await StatusBarWithHeadAsync("Fix a typo");
        using var owner = host;

        var subject = FindDescendants<TextBlock>(bar).Single(text => text.Text == "Fix a typo");
        Assert.True(subject.ActualWidth > 0);
        Assert.True(subject.ActualWidth < (double)Application.Current.FindResource("StatusHeadSubjectMaxWidth") - 20, "A short subject keeps its own width.");
    });

    [Fact]
    public Task TheHeadItemTooltip_HoldsTheFullSubjectTheAuthorAndTheAge() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await StatusBarWithHeadAsync(LongSubject);
        using var owner = host;

        var head = FindDescendants<Wpf.Ui.Controls.Button>(bar).Single(button => button.Command == host.StatusBar.OpenHeadCommand);
        var tip = Assert.IsType<string>(head.ToolTip);
        Assert.Contains(LongSubject, tip, StringComparison.Ordinal);
        Assert.Contains("Ada", tip, StringComparison.Ordinal);
        Assert.Contains("ago", tip, StringComparison.Ordinal);
    });

    [Fact]
    public Task TheHeadItem_IsTwelvePixelsInTheSecondaryColour_AndCapsAtTheDemoWidth() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
        var bar = new ShellStatusBar { DataContext = host.StatusBar };

        await LayOutAsync(bar);

        var head = FindDescendants<Wpf.Ui.Controls.Button>(bar).Single(button => button.Command == host.StatusBar.OpenHeadCommand);
        Assert.Equal((double)Application.Current.FindResource("FontSizeCaption"), head.FontSize);
        Assert.Equal(BrushColor("T2Brush"), ((SolidColorBrush)head.Foreground).Color);
        Assert.Equal((double)Application.Current.FindResource("StatusHeadItemMaxWidth"), head.MaxWidth);
    });

    [Fact]
    public Task WhileBisecting_TheStashButtonStaysInTheStatusBar_OffWithTheReason() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Gate.SetMode(AppMode.Bisect);
        var bar = new ShellStatusBar { DataContext = host.StatusBar };

        await LayOutAsync(bar);

        var stash = FindDescendant<cGitDiff.Stash.StashPickerButton>(bar)!;
        var button = Assert.IsType<Wpf.Ui.Controls.Button>(stash.FindName("ToggleButton"));
        Assert.Equal(Visibility.Visible, stash.Visibility);
        Assert.False(button.IsEnabled);
        Assert.True(ToolTipService.GetShowOnDisabled(button));
        Assert.Equal(AppModeGate.BisectDisabledReason, button.ToolTip);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheStatusBar_RendersUpstreamHeadAndTheRunningOperation() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 1, 0));
        var bar = new ShellStatusBar { DataContext = host.StatusBar };

        await LayOutAsync(bar);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheGitLog_RendersRows_WithTheOutputOpen() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Log.Add(Entry("status --short", GitRunState.Succeeded));
        host.Log.Add(Entry("push", GitRunState.Failed));
        host.GitLog.IsOpen = true;
        host.GitLog.Rows[1].IsExpanded = true;
        var drawer = new ShellGitLog { DataContext = host.GitLog };

        await LayOutAsync(drawer);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheStateBar_RendersAnEntryWithAnAccentAndADisabledButton() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.StateSource.Entries =
        [
            new ShellStateBarEntry("rebase", ShellStateBarSeverity.Warning, "Rebase in progress", [new ShellStateBarAction("Resolve", new CountingCommand()) { IsAccent = true, ToolTip = "Open the conflict page" }]),
        ];
        var bar = new ShellStateBar { DataContext = host.StateBar };

        await LayOutAsync(bar);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheWelcomePage_RendersTheRecentList() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Settings.Store.Update<ShellSettings>(settings => settings.WithRecent(@"C:\work\app", DateTimeOffset.Now.AddHours(-1)));
        var commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, null!, host.GitClient, null!, host.Toasts);
        var page = new WelcomePage { DataContext = new WelcomeViewModel(host.Settings.Store, commands, host.Windows, host.Workspace, host.Time, new WelcomeWorktreeCounter(host.GitClient)) };

        await LayOutAsync(page);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task ThePalette_RendersItsRows_WithHighlights() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        var launcher = new PaletteLauncher();
        var registry = new PaletteCommandRegistry([new FakePaletteSource(new PaletteCommand("a.one", "Open repository", "Repository", new CountingCommand(), true))]);
        var palette = new PaletteViewModel(launcher, registry, host.Gate, host.Workspace, new PaletteGoToIndex(host.Workspace, host.GitClient, null!), new FakeLogService(), new FakeNavigator(), host.Settings.Store);
        var overlay = new PaletteOverlay { DataContext = palette };
        launcher.Open(PaletteMode.Commands);
        palette.Query = ">open";

        await LayOutAsync(overlay);

        Assert.Equal(Visibility.Visible, overlay.Visibility);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheRepositoryDialog_RendersThroughItsDataTemplate() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var model = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Clone, new FakeFileDialogs());
        var presenter = new ContentPresenter { Content = model };

        await LayOutAsync(presenter);

        Assert.NotNull(FindDescendant<ShellRepositoryDialogContent>(presenter));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheAskPassWindow_ShowsThePromptAndTheRightField() => wpf.RunAsync(() =>
    {
        var window = new ShellAskPassWindow();

        window.Configure("Password for 'https://host':", true);
        Assert.Equal("Password for 'https://host':", ((TextBlock)window.FindName("PromptText")).Text);
        Assert.Equal(Visibility.Visible, ((UIElement)window.FindName("SecretInput")).Visibility);
        Assert.Equal(Visibility.Collapsed, ((UIElement)window.FindName("PlainInput")).Visibility);

        window.Configure("Username for 'https://host':", false);
        Assert.Equal(Visibility.Visible, ((UIElement)window.FindName("PlainInput")).Visibility);
        window.Close();
    });

    private static FrameworkElement SlotOf(FrameworkElement button)
    {
        // The slot that holds the button is the one the bar shows or collapses.
        return Assert.IsAssignableFrom<FrameworkElement>(button.Parent);
    }

    private static bool Shown(FrameworkElement element)
    {
        // Nothing here is attached to a window, so a collapsed element is told from a shown one by its laid out size.
        return element.ActualWidth > 0 && element.ActualHeight > 0;
    }

    private static Color BrushColor(string key)
    {
        return ((SolidColorBrush)Application.Current.FindResource(key)).Color;
    }

    private static Wpf.Ui.Controls.Button Button(FrameworkElement root, string name)
    {
        return Assert.IsType<Wpf.Ui.Controls.Button>(root.FindName(name));
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var inner in FindDescendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    private static double Left(FrameworkElement element, FrameworkElement ancestor)
    {
        return element.TransformToAncestor(ancestor).Transform(new Point(0, 0)).X;
    }

    private static Border FindSeparatorBefore(FrameworkElement menu)
    {
        var panel = Assert.IsType<StackPanel>(menu.Parent);
        var separator = Assert.IsType<Border>(panel.Children[panel.Children.IndexOf(menu) - 1]);
        Assert.Equal(1, separator.ActualWidth);
        return separator;
    }

    private static T? FindDescendant<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
