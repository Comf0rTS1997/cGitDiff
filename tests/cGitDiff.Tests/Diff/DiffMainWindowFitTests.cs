using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for a diff embedded in the main window: it must fit the page card at every window size, so its last line and its horizontal scroll bar are never hidden below the page.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffMainWindowFitTests
{
    private const int LongLines = 150;
    private const int LineLength = 220;
    private const int SettlePasses = 6;
    private const int WaitPasses = 80;
    private const int PassDelayMilliseconds = 50;
    private const int SecondCommitRow = 1;
    private const double SavedDetailsHeight = 900;
    private const double DrawerWindowWidth = 1000;
    private const double DrawerWindowHeight = 700;
    private const double Tolerance = 1;

    private readonly WpfAppFixture wpf;

    public DiffMainWindowFitTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public static TheoryData<double, double, DiffViewMode> WindowSizes => new()
    {
        { 1280, 800, DiffViewMode.Inline },
        { 1000, 600, DiffViewMode.Inline },
        { 800, 520, DiffViewMode.Inline },
        { 1280, 800, DiffViewMode.Split },
        { 1000, 600, DiffViewMode.Split },
        { 800, 520, DiffViewMode.Split },
    };

    public static TheoryData<DiffViewMode> Modes => new() { DiffViewMode.Inline, DiffViewMode.Split };

    private static string Lines(int count, int length, string tag)
    {
        var text = new StringBuilder();

        for (int i = 0; i < count; i++)
        {
            text.Append(tag).Append(i).Append(' ').Append(new string('x', length)).Append('\n');
        }

        return text.ToString();
    }

    private static T? FindFirst<T>(DependencyObject root, Func<T, bool> where)
        where T : DependencyObject
    {
        if (root is T found && where(found))
        {
            return found;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            T? inner = FindFirst(VisualTreeHelper.GetChild(root, i), where);

            if (inner is not null)
            {
                return inner;
            }
        }

        return default;
    }

    private static async Task PassAsync(FrameworkElement root, Size size)
    {
        root.Measure(size);
        root.Arrange(new Rect(new Point(0, 0), size));
        root.UpdateLayout();
        await Task.Delay(PassDelayMilliseconds);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static async Task UntilAsync(FrameworkElement root, Size size, Func<bool> done)
    {
        for (int pass = 0; pass < WaitPasses && !done(); pass++)
        {
            await PassAsync(root, size);
        }

        Assert.True(done(), "The page did not reach the state the test needs.");

        for (int pass = 0; pass < SettlePasses; pass++)
        {
            await PassAsync(root, size);
        }
    }

    private static Rect RectIn(FrameworkElement element, FrameworkElement root)
    {
        return element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    // Nothing from the diff up to the card may hang below the space its parent has, and the horizontal bar of every pane that has one lies inside the card.
    private static void AssertDiffFitsTheCard(ShellWindow window, FrameworkElement root)
    {
        var card = (FrameworkElement)window.FindName("PageCard");
        Rect page = RectIn(card, root);
        DiffTextHost host = FindFirst<DiffTextHost>(root, _ => true)!;

        for (var element = (FrameworkElement)host; !ReferenceEquals(element, card); element = (FrameworkElement)VisualTreeHelper.GetParent(element))
        {
            var parent = (FrameworkElement)VisualTreeHelper.GetParent(element);
            Assert.True(RectIn(element, root).Bottom <= RectIn(parent, root).Bottom + Tolerance, $"{element.GetType().Name} ends at {RectIn(element, root).Bottom} but its parent {parent.GetType().Name} ends at {RectIn(parent, root).Bottom}.");
        }

        Assert.True(RectIn(host, root).Bottom <= page.Bottom + Tolerance);

        DiffTextPane[] wide = new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>().Where(pane => pane.MaxScrollLeft > Tolerance).ToArray();
        Assert.NotEmpty(wide);

        foreach (DiffTextPane pane in wide)
        {
            ScrollBar? bar = FindFirst<ScrollBar>(pane, candidate => candidate.Orientation == Orientation.Horizontal && candidate.Visibility == Visibility.Visible && candidate.ActualHeight > 0);
            Assert.NotNull(bar);
            Assert.True(RectIn(bar, root).Bottom <= page.Bottom + Tolerance, "The horizontal scroll bar hangs below the page.");
        }
    }

    private static async Task<(ShellWindow Window, FrameworkElement Root)> OpenShellAsync(IServiceScope scope, TempRepo repo)
    {
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        await scope.ServiceProvider.GetRequiredService<IWorkspace>().SwitchToAsync(repo.Path, CancellationToken.None);
        window.ApplyTemplate();
        return (window, (FrameworkElement)VisualTreeHelper.GetChild(window, 0));
    }

    // The mode the diff is laid out in is the one the test asked for, so a pane that is missing or left over fails the wait.
    private static bool DiffIsLaidOut(FrameworkElement root, DiffViewMode mode)
    {
        DiffTextHost? host = FindFirst<DiffTextHost>(root, _ => true);
        return host?.PrimaryPane is { HasLayout: true } && (mode == DiffViewMode.Inline ? host.SecondaryPane is null : host.SecondaryPane is { HasLayout: true });
    }

    [Theory]
    [MemberData(nameof(WindowSizes))]
    public Task A_diff_on_the_changes_page_fits_the_page_card(double width, double height, DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        using var repo = TempRepo.Init();
        repo.CommitFile("a.txt", Lines(10, LineLength, "old"), "first");
        repo.Write("a.txt", Lines(LongLines, LineLength, "new"));
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SettingsStore>().Update<DiffSettings>(current => current with { Mode = mode });
        (ShellWindow window, FrameworkElement root) = await OpenShellAsync(scope, repo);
        var size = new Size(width, height);

        try
        {
            await scope.ServiceProvider.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.Changes, null);
            await UntilAsync(root, size, () => DiffIsLaidOut(root, mode));

            AssertDiffFitsTheCard(window, root);
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [MemberData(nameof(WindowSizes))]
    public Task A_diff_in_the_history_details_fits_the_page_card(double width, double height, DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        await AssertHistoryDetailsFitAsync(width, height, mode, 0);
    });

    [Theory]
    [MemberData(nameof(WindowSizes))]
    public Task A_diff_in_the_history_details_fits_the_page_card_when_a_taller_window_saved_its_height(double width, double height, DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        await AssertHistoryDetailsFitAsync(width, height, mode, SavedDetailsHeight);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public Task A_diff_in_the_history_details_fits_the_page_card_while_the_git_log_drawer_is_open(DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        await AssertHistoryDetailsFitAsync(DrawerWindowWidth, DrawerWindowHeight, mode, 0, true);
    });

    private async Task AssertHistoryDetailsFitAsync(double width, double height, DiffViewMode mode, double savedDetailsHeight)
    {
        await AssertHistoryDetailsFitAsync(width, height, mode, savedDetailsHeight, false);
    }

    private async Task AssertHistoryDetailsFitAsync(double width, double height, DiffViewMode mode, double savedDetailsHeight, bool isGitLogOpen)
    {
        using var repo = TempRepo.Init();
        repo.CommitFile("a.txt", Lines(10, LineLength, "old"), "first");
        repo.CommitFile("a.txt", Lines(LongLines, LineLength, "new"), "second");
        repo.CommitFile("b.txt", Lines(5, 5, "b"), "third");
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SettingsStore>().Update<DiffSettings>(current => current with { Mode = mode });
        (ShellWindow window, FrameworkElement root) = await OpenShellAsync(scope, repo);
        var size = new Size(width, height);

        try
        {
            ((ShellViewModel)window.DataContext).GitLog.IsOpen = isGitLogOpen;
            await scope.ServiceProvider.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.History, null);
            await UntilAsync(root, size, () => FindFirst<ListBox>(root, list => list.Name == "RowsList")?.Items.Count > SecondCommitRow);
            var page = FindFirst<HistoryPage>(root, _ => true)!;

            if (savedDetailsHeight > 0)
            {
                ((HistoryViewModel)page.DataContext).DetailsHeight = savedDetailsHeight;
            }

            ((HistoryViewModel)page.DataContext).Details.Diff.Mode = mode;
            FindFirst<ListBox>(root, list => list.Name == "RowsList")!.SelectedIndex = SecondCommitRow;
            await UntilAsync(root, size, () => DiffIsLaidOut(root, mode));

            AssertDiffFitsTheCard(window, root);
        }
        finally
        {
            window.Close();
        }
    }
}
