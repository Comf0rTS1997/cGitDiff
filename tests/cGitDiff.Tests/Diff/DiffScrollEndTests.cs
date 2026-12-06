using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the shaking of a diff scrolled to its end: the two panes of a split view handed each other offsets they could not show and never settled.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffScrollEndTests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 400;
    private const int Hunks = 60;
    private const int FileLines = 3000;
    private const int LinesPerHunkStep = 50;
    private const int SettlePasses = 16;
    private const int OvershootNotches = 8;
    private const int SettledAfterPasses = 6;
    private const int HunkInTheMiddle = Hunks / 2;
    private const double UserPlace = 3000;
    private const int HunksBeforeTheEnd = 10;
    private const double Tolerance = 0.5;

    private readonly WpfAppFixture wpf;

    public DiffScrollEndTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        wpf.RunAsync(DiffPaneLayoutKit.Forget).Wait();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    // Many small hunks with collapsed regions between them, so the view holds tall hunk and collapsed rows all the way down.
    private static DiffFile ManyHunks()
    {
        var text = new StringBuilder();
        text.Append("diff --git a/f.txt b/f.txt\nindex 1111111..2222222 100644\n--- a/f.txt\n+++ b/f.txt\n");

        for (int k = 1; k <= Hunks; k++)
        {
            int start = (k * LinesPerHunkStep) - 3;
            text.Append($"@@ -{start},7 +{start},7 @@\n");
            AppendLines(text, ' ', start, 3);
            text.Append($"-line {k * LinesPerHunkStep}\n+LINE {k * LinesPerHunkStep}\n");
            AppendLines(text, ' ', (k * LinesPerHunkStep) + 1, 3);
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    private static void AppendLines(StringBuilder text, char prefix, int first, int count)
    {
        for (int i = 0; i < count; i++)
        {
            text.Append(prefix).Append("line ").Append(first + i).Append('\n');
        }
    }

    // Every case runs with the unchanged regions shown and collapsed: the first is what a user sees by default, the second adds a tall collapsed row between the hunks.
    public static TheoryData<DiffViewMode, bool> Views => new()
    {
        { DiffViewMode.Inline, true },
        { DiffViewMode.Inline, false },
        { DiffViewMode.Split, true },
        { DiffViewMode.Split, false },
    };

    public static TheoryData<bool> Layouts => new() { true, false };

    private async Task<(DiffTextHost Host, Border Root)> ShowAsync(DiffViewModelHarness harness, DiffViewMode mode, bool isWholeFile)
    {
        DiffPaneLayoutKit.WearAvalonTemplate();
        harness.Diffs.Response = ManyHunks();
        harness.Contents.Sides[DiffSide.New] = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, FileLines).Select(i => $"line {i}\n")));
        harness.ViewModel.Mode = mode;
        await harness.LoadShowingAsync(harness.Unstaged, isWholeFile);
        var root = new Border { Child = new DiffView { DataContext = harness.ViewModel }, Width = Width, Height = Height };
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");
        Assert.Equal(mode == DiffViewMode.Split, host.SecondaryPane is not null);
        return (host, root);
    }

    // The diff is shown and laid out while the file is still being read; the read ends after the user has placed the view, and its document lands before the next layout pass.
    private async Task<(DiffTextHost Host, Border Root, Func<Task> LandTheFile)> ShowBeforeTheFileArrivesAsync(DiffViewModelHarness harness, DiffViewMode mode, bool isWholeFile)
    {
        DiffPaneLayoutKit.WearAvalonTemplate();
        var gate = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Contents.Responder = (_, _, _) => gate.Task;
        harness.Diffs.Response = ManyHunks();
        harness.ViewModel.Mode = mode;
        harness.Settings.Update<DiffSettings>(current => current with { CollapseUnchanged = !isWholeFile, Mode = mode });
        harness.ViewModel.AttachToSettings();
        await harness.ViewModel.LoadAsync(harness.Unstaged, CancellationToken.None);
        var root = new Border { Child = new DiffView { DataContext = harness.ViewModel }, Width = Width, Height = Height };
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");

        for (int pass = 0; pass < SettledAfterPasses; pass++)
        {
            await PassAsync(root);
        }

        Assert.False(harness.ViewModel.HasNewSideLines, "The file had arrived, so the test shows nothing.");

        // Handlers run in the order they were added, so this one sees the document after the host has shown it.
        var landed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DiffViewModel.Document))
            {
                landed.TrySetResult();
            }
        };

        return (host, root, async () =>
        {
            gate.SetResult(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, FileLines).Select(i => $"line {i}\n"))));
            await landed.Task;
        });
    }

    // The top of a hunk header row, which is the tall kind of row the editor has not measured until it comes into view; a window of plain code rows would not make the extent grow.
    private static double TopOfHunk(DiffTextPane pane, int hunk)
    {
        int row = Array.FindIndex(pane.Model!.Rows, candidate => candidate.Kind == DiffRowKind.HunkHeader && candidate.HunkIndex == hunk);
        return pane.TextArea.TextView.GetVisualTopByDocumentLine(row + 1);
    }

    private static async Task PassAsync(FrameworkElement root)
    {
        root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Render);
    }

    // The editor counts an undrawn hunk or collapsed row at the code row height, so the extent grows after the one request and the view must follow it unasked.
    private static async Task AskForTheEndAsync(FrameworkElement root, Action ask)
    {
        ask();

        for (int pass = 0; pass < SettledAfterPasses; pass++)
        {
            await PassAsync(root);
        }
    }

    // Counts what each pane reports from now on, and returns the offsets seen over the passes that follow.
    private static async Task<(int Changes, List<double[]> Offsets)> WatchAsync(DiffTextHost host, FrameworkElement root)
    {
        int changes = 0;
        List<DiffTextPane> panes = new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>().ToList();

        foreach (DiffTextPane pane in panes)
        {
            pane.TextArea.TextView.ScrollOffsetChanged += (_, _) => changes++;
        }

        var offsets = new List<double[]>();

        for (int pass = 0; pass < SettlePasses; pass++)
        {
            await PassAsync(root);
            offsets.Add(panes.Select(pane => pane.ScrollTop).ToArray());
        }

        return (changes, offsets);
    }

    private static void AssertSettled(DiffTextHost host, int changes, List<double[]> offsets)
    {
        Assert.Equal(0, changes);
        Assert.All(offsets, pass => Assert.All(pass, top => Assert.Equal(offsets[0][0], top, Tolerance)));

        foreach (DiffTextPane pane in new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>())
        {
            Assert.InRange(pane.ScrollTop, pane.MaxScrollTop - Tolerance, pane.MaxScrollTop + Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_view_asked_for_the_end_settles_there_and_nothing_keeps_moving(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane shown = host.SecondaryPane ?? host.PrimaryPane!;

        await AskForTheEndAsync(root, shown.ScrollToEnd);

        (int changes, List<double[]> offsets) = await WatchAsync(host, root);

        AssertSettled(host, changes, offsets);
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task Wheeling_on_past_the_end_settles_at_the_end_and_nothing_keeps_moving(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane under = host.SecondaryPane ?? host.PrimaryPane!;
        var scroll = (IScrollInfo)under.TextArea.TextView;
        await AskForTheEndAsync(root, () => under.ScrollTopTo(under.MaxScrollTop));

        for (int notch = 0; notch < OvershootNotches; notch++)
        {
            scroll.MouseWheelDown();
        }

        for (int pass = 0; pass < 3; pass++)
        {
            await PassAsync(root);
        }

        (int changes, List<double[]> offsets) = await WatchAsync(host, root);

        AssertSettled(host, changes, offsets);
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_pane_asked_for_more_than_it_can_show_is_put_back_and_the_other_pane_is_not_set_off(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane first = host.PrimaryPane!;

        await AskForTheEndAsync(root, () => first.ScrollTopTo(first.ScrollExtent));

        (int changes, List<double[]> offsets) = await WatchAsync(host, root);

        AssertSettled(host, changes, offsets);
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public Task The_extent_of_a_pane_does_not_change_once_the_end_is_on_screen(bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Split, isWholeFile);
        DiffTextPane pane = host.PrimaryPane!;
        pane.ScrollToEnd();
        for (int pass = 0; pass < 3; pass++)
        {
            await PassAsync(root);
        }

        double extent = pane.ScrollExtent;
        for (int pass = 0; pass < SettlePasses; pass++)
        {
            await PassAsync(root);
            Assert.Equal(extent, pane.ScrollExtent, Tolerance);
        }
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_view_at_the_end_stays_there_while_the_rows_above_it_are_measured(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane shown = host.SecondaryPane ?? host.PrimaryPane!;
        double firstExtent = shown.ScrollExtent;

        await AskForTheEndAsync(root, shown.ScrollToEnd);

        Assert.True(shown.ScrollExtent > firstExtent + Tolerance, "the extent was exact from the start, so there is no growth to follow");

        foreach (DiffTextPane pane in new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>())
        {
            Assert.Equal(pane.MaxScrollTop, pane.ScrollTop, Tolerance);
        }
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_view_scrolled_up_from_the_end_is_not_pulled_back_when_the_extent_grows(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane shown = host.SecondaryPane ?? host.PrimaryPane!;
        await AskForTheEndAsync(root, shown.ScrollToEnd);
        double extentAtEnd = shown.ScrollExtent;
        double chosen = TopOfHunk(shown, Hunks - HunksBeforeTheEnd);

        await AskForTheEndAsync(root, () => shown.ScrollTopTo(chosen));

        Assert.True(shown.ScrollExtent > extentAtEnd + Tolerance, "no row came into view, so the extent had no reason to grow");
        Assert.Equal(chosen, shown.ScrollTop, Tolerance);

        foreach (DiffTextPane pane in new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>())
        {
            Assert.Equal(chosen, pane.ScrollTop, Tolerance);
        }
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_document_that_lands_late_never_moves_a_view_the_user_has_already_placed(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root, Func<Task> landTheFile) = await ShowBeforeTheFileArrivesAsync(harness, mode, isWholeFile);
        DiffTextPane shown = host.SecondaryPane ?? host.PrimaryPane!;

        await landTheFile();
        shown.ScrollTopTo(UserPlace);
        for (int pass = 0; pass < SettlePasses; pass++)
        {
            await PassAsync(root);
        }

        Assert.True(harness.ViewModel.HasNewSideLines, "The file never arrived, so the test shows nothing.");

        foreach (DiffTextPane pane in new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>())
        {
            Assert.Equal(UserPlace, pane.ScrollTop, Tolerance);
        }
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_view_in_the_middle_of_the_diff_stays_where_it_is_while_the_extent_grows(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, isWholeFile);
        DiffTextPane shown = host.SecondaryPane ?? host.PrimaryPane!;
        double firstExtent = shown.ScrollExtent;
        double middle = TopOfHunk(shown, HunkInTheMiddle);

        await AskForTheEndAsync(root, () => shown.ScrollTopTo(middle));

        Assert.True(shown.ScrollExtent > firstExtent + Tolerance, "no row came into view, so the extent had no reason to grow");

        foreach (DiffTextPane pane in new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>())
        {
            Assert.Equal(middle, pane.ScrollTop, Tolerance);
        }
    });
}
