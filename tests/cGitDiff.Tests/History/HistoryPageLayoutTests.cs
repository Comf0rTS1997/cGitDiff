using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed partial class HistoryPageLayoutTests
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const int RealizedRowLimit = 60;
    private const int MadeRowLimit = 120;

    private const int PagedRows = 10_000;
    private const int BoundLoadRows = 4_000;
    private const int AliveRowLimit = 1_100;
    private static readonly TimeSpan PagedLoadLimit = TimeSpan.FromSeconds(5);

    private readonly WpfAppFixture wpf;
    private readonly ITestOutputHelper output;

    public HistoryPageLayoutTests(WpfAppFixture wpf, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.output = output;
    }

    [GeneratedRegex(@"\b[A-Z][A-Za-z0-9]*24\b")]
    private static partial Regex SymbolName();

    [Fact]
    public Task A_long_history_creates_row_view_models_and_containers_only_for_what_is_visible() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(1200));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.NotifyViewport(900);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count >= 1000);
        var page = new HistoryPage { DataContext = host.Model };

        await LayOutAsync(page);

        var list = (ListBox)page.FindName("RowsList");
        VirtualizingStackPanel panel = FindDescendant<VirtualizingStackPanel>(list)!;
        Assert.InRange(panel.Children.Count, 1, RealizedRowLimit);
        Assert.True(host.Model.Rows.MadeRowCount < MadeRowLimit, $"{host.Model.Rows.MadeRowCount} row view models were made.");
        Assert.True(VirtualizingPanel.GetIsVirtualizing(list));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(list));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task A_list_bound_before_the_history_loads_keeps_a_bounded_number_of_row_view_models() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(BoundLoadRows));
        var page = new HistoryPage { DataContext = host.Model };
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await LayOutAsync(page);

        host.Model.NotifyViewport(BoundLoadRows);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count == BoundLoadRows);
        await LayOutAsync(page);

        Assert.True(host.Model.Rows.MadeRowCount <= AliveRowLimit, $"{host.Model.Rows.MadeRowCount} row view models are alive.");
    });

    [Fact]
    public Task Loading_thousands_of_rows_into_the_list_keeps_each_page_cheap() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(PagedRows));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();

        host.Model.NotifyViewport(PagedRows);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count == PagedRows);
        await LayOutAsync(page);

        TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        output.WriteLine($"{PagedRows} rows in {PagedRows / Core.History.HistoryCommitBatch.BatchSize} pages into the list: {elapsed.TotalMilliseconds:F0} ms");
        Assert.True(elapsed < PagedLoadLimit, $"Loading {PagedRows} rows took {elapsed.TotalMilliseconds:F0} ms.");
    });

    [Fact]
    public Task Rows_with_pills_and_lanes_draw_without_errors() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new HistoryTestHost(MergeyHistory());
        var head = new Core.Repo.RepoHeadInfo("main", HistoryTestGraph.IdOf("m0"));
        host.Refs.Refs = new Core.Repo.RepoRefs(
            [new Core.Repo.LocalBranchInfo("main", HistoryTestGraph.IdOf("m0"), true, "origin/main", 0, 0, false, null, DateTimeOffset.UnixEpoch)],
            [new Core.Repo.RemoteBranchInfo("origin/main", "origin", HistoryTestGraph.IdOf("m0"), DateTimeOffset.UnixEpoch)],
            [new Core.Repo.TagInfo("v1", HistoryTestGraph.IdOf("m0"), HistoryTestGraph.IdOf("m0"), false, string.Empty, DateTimeOffset.UnixEpoch)],
            head,
            null);
        host.Status.Changes = 2;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.LeadingRows == 1);
        var page = new HistoryPage { DataContext = host.Model };

        await LayOutAsync(page);
        DrawingRecording.OfDrawn(page);

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task Picking_a_row_in_the_list_opens_the_details_pane_below() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        var list = (ListBox)page.FindName("RowsList");

        list.SelectedIndex = 2;
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        await LayOutAsync(page);

        Assert.True(host.Model.IsDetailsOpen);
        var detailsRow = (RowDefinition)page.FindName("DetailsRow");
        Assert.True(detailsRow.Height.IsAbsolute);
        Assert.True(detailsRow.Height.Value > 0);
        Assert.IsType<HistoryDetailsViewModel>(((ContentControl)page.FindName("DetailsHost")).Content);

        host.Model.CloseDetails();
        await LayOutAsync(page);
        Assert.True(detailsRow.Height.IsAuto);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_graph_cell_is_as_wide_as_its_lanes_and_draws_every_segment_kind() => wpf.RunAsync(() =>
    {
        var graph = new HistoryTestGraph();

        for (int tip = 0; tip < 6; tip++)
        {
            graph.Add($"t{tip}", $"p{tip}");
        }

        graph.Add("merge", "p0", "p1");

        for (int parent = 0; parent < 6; parent++)
        {
            graph.Add($"p{parent}");
        }

        HistoryGraphLayout layout = graph.Layout(new HistoryGraphLayoutOptions { MaxLanes = 4 });
        var style = (Style)Application.Current.FindResource(typeof(HistoryGraphCell));
        var metrics = (HistoryGraphMetrics)style.Setters.OfType<Setter>().Single(setter => setter.Property == HistoryGraphCell.MetricsProperty).Value;

        for (int row = 0; row < layout.RowCount; row++)
        {
            var cell = new HistoryGraphCell { Style = style, Layout = layout, CommitIndex = row, LaneCount = layout.LaneCount, IsHead = row == 0, Height = LaneHeight() };
            cell.Measure(new Size(LayoutWidth, LayoutHeight));
            cell.Arrange(new Rect(cell.DesiredSize));
            Assert.Equal(metrics.Padding + (layout.LaneCount * metrics.LaneWidth) + metrics.TrailingPadding, cell.DesiredSize.Width);
            DrawingRecording.OfDrawn(cell);
        }

        var uncommitted = new HistoryGraphCell { Style = style, IsUncommitted = true, LaneCount = 1, Height = LaneHeight() };
        uncommitted.Measure(new Size(LayoutWidth, LayoutHeight));
        uncommitted.Arrange(new Rect(uncommitted.DesiredSize));
        DrawingRecording.OfDrawn(uncommitted);
    });

    [Fact]
    public void Every_symbol_name_used_in_the_history_xaml_exists_in_the_icon_font()
    {
        string folder = FindHistorySourceFolder();
        List<string> unknown = [];

        foreach (string file in Directory.EnumerateFiles(folder, "*.xaml"))
        {
            foreach (Match match in SymbolName().Matches(File.ReadAllText(file)))
            {
                if (!Enum.IsDefined(typeof(SymbolRegular), match.Value))
                {
                    unknown.Add($"{Path.GetFileName(file)}: {match.Value}");
                }
            }
        }

        Assert.True(unknown.Count == 0, string.Join(Environment.NewLine, unknown));
    }

    [Fact]
    public Task The_commit_window_shows_a_commit_with_the_details_pane() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        var window = new HistoryCommitWindow(host.Details, host.Dialogs, host.Toasts, host.Workspace, host.Navigator, new WindowingPageAccess());
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));

        window.ApplyTemplate();
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        await LayOutAsync(root);

        Assert.False(host.Details.CanOpenInWindow);
        Assert.Equal("c3", host.Details.Title);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        window.Close();
    });

    [Fact]
    public Task The_commit_window_follows_a_branch_switch_in_its_worktree() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        host.Refs.Refs = BranchRefs("feature");
        var window = new HistoryCommitWindow(host.Details, host.Dialogs, host.Toasts, host.Workspace, host.Navigator, new WindowingPageAccess());
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        Assert.Contains("Reset feature to here", host.Details.BuildMoreMenu().Select(item => item.Header));

        host.Refs.Refs = BranchRefs("main");
        host.Workspace.RequestRefresh(Core.Repo.RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => host.Details.BuildMoreMenu().Any(item => item.Header == "Reset main to here"));

        window.Close();
        host.Refs.Refs = BranchRefs("topic");
        host.Workspace.RequestRefresh(Core.Repo.RepoChangeFlags.Refs);
        await Task.Delay(100);
        Assert.DoesNotContain("Reset topic to here", host.Details.BuildMoreMenu().Select(item => item.Header));
    });

    private static Core.Repo.RepoRefs BranchRefs(string branch)
    {
        var head = HistoryTestGraph.IdOf("c0");
        var branches = new List<Core.Repo.LocalBranchInfo> { new(branch, head, true, null, 0, 0, false, null, DateTimeOffset.UnixEpoch) };
        return new Core.Repo.RepoRefs(branches, [], [], new Core.Repo.RepoHeadInfo(branch, head), null);
    }

    private static double LaneHeight()
    {
        return (double)Application.Current.FindResource("RowHeight");
    }

    private static IReadOnlyList<HistoryCommitHeader> MergeyHistory()
    {
        return new HistoryTestGraph()
            .Add("m0", "m1", "s1")
            .Add("m1", "m2")
            .Add("s1", "m2")
            .Add("m2", "m3")
            .Add("m3")
            .Commits;
    }

    private static string FindHistorySourceFolder()
    {
        string? folder = AppContext.BaseDirectory;

        while (folder is not null)
        {
            string candidate = Path.Combine(folder, "src", "cGitDiff", "History");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            folder = Path.GetDirectoryName(folder);
        }

        throw new DirectoryNotFoundException("The History source folder was not found above the test output.");
    }

    private static T? FindDescendant<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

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

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }
}
