using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Tests for the place of a view while the unchanged regions open or close: the lines on screen stay the same lines, and a file opens at its first change either way.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffWholeFileScrollTests : IDisposable
{
    private const double Width = 900;
    private const double Height = 400;
    private const int FileLines = 3000;
    private const int FirstChange = 1500;
    private const int SecondChange = 2500;
    private const int Context = 3;
    private const int SettlePasses = 6;
    private const int WaitPasses = 100;
    private const int PassDelayMilliseconds = 20;
    private const double Tolerance = 0.5;

    private readonly WpfAppFixture wpf;

    public DiffWholeFileScrollTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        wpf.RunAsync(DiffPaneLayoutKit.Forget).Wait();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static DiffFile TwoFarChanges()
    {
        var text = new StringBuilder();
        text.Append("diff --git a/f.txt b/f.txt\nindex 1111111..2222222 100644\n--- a/f.txt\n+++ b/f.txt\n");

        foreach (int change in new[] { FirstChange, SecondChange })
        {
            int first = change - Context;
            text.Append($"@@ -{first},{(2 * Context) + 1} +{first},{(2 * Context) + 1} @@\n");

            for (int line = first; line < change; line++)
            {
                text.Append($" line {line}\n");
            }

            text.Append($"-line {change}\n+LINE {change}\n");

            for (int line = change + 1; line <= change + Context; line++)
            {
                text.Append($" line {line}\n");
            }
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    private static async Task PassAsync(FrameworkElement root)
    {
        root.UpdateLayout();
        await Task.Delay(PassDelayMilliseconds);
        await Dispatcher.Yield(DispatcherPriority.Render);
    }

    private static async Task SettleAsync(FrameworkElement root, Func<bool> until)
    {
        for (int pass = 0; pass < WaitPasses && !until(); pass++)
        {
            await PassAsync(root);
        }

        Assert.True(until(), "The view did not reach the state the test needs.");

        for (int pass = 0; pass < SettlePasses; pass++)
        {
            await PassAsync(root);
        }
    }

    private async Task<(DiffTextHost Host, Border Root)> OpenAsync(DiffViewModelHarness harness, DiffViewMode mode)
    {
        DiffPaneLayoutKit.WearAvalonTemplate();
        harness.Diffs.Response = TwoFarChanges();
        harness.Contents.Sides[DiffSide.New] = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, FileLines).Select(i => (i is FirstChange or SecondChange ? $"LINE {i}" : $"line {i}") + "\n")));
        harness.ViewModel.Mode = mode;
        var root = new Border { Child = new DiffView { DataContext = harness.ViewModel }, Width = Width, Height = Height };
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        await harness.ViewModel.LoadAsync(harness.Unstaged, CancellationToken.None);
        var host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");
        await SettleAsync(root, () => host.PrimaryPane is { HasLayout: true } && harness.Contents.Reads > 0);
        return (host, root);
    }

    // The new line numbers of the code rows on screen, in the pane that carries them.
    private static int[] LinesOnScreen(DiffTextHost host)
    {
        DiffTextPane pane = host.SecondaryPane ?? host.PrimaryPane!;
        TextView view = pane.TextArea.TextView;
        return view.VisualLines.Select(line => pane.Model!.Rows[line.FirstDocumentLine.LineNumber - 1]).Where(row => row.Kind == DiffRowKind.Code && row.NewLineNumber > 0).Select(row => row.NewLineNumber).ToArray();
    }

    [Theory]
    [InlineData(DiffViewMode.Inline)]
    [InlineData(DiffViewMode.Split)]
    public Task A_file_opens_at_its_first_change_with_the_unchanged_regions_shown_or_collapsed(DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        foreach (bool collapse in new[] { false, true })
        {
            using var harness = new DiffViewModelHarness();
            harness.Settings.Update<DiffSettings>(current => current with { CollapseUnchanged = collapse });
            harness.ViewModel.AttachToSettings();
            (_, Border root) = await OpenAsync(harness, mode);
            DiffTextHost host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");

            int[] shown = LinesOnScreen(host);

            Assert.Equal(!collapse, harness.ViewModel.IsWholeFile);
            Assert.Contains(FirstChange, shown);
            Assert.Equal(collapse, shown.Contains(SecondChange));
        }
    });

    [Theory]
    [InlineData(DiffViewMode.Inline)]
    [InlineData(DiffViewMode.Split)]
    public Task Flipping_the_view_keeps_the_lines_on_screen_in_place(DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await OpenAsync(harness, mode);
        DiffTextPane scrolled = host.SecondaryPane ?? host.PrimaryPane!;
        int topLine = LinesOnScreen(host).Min();
        double offsetBefore = scrolled.ScrollTop;

        harness.ViewModel.ToggleWholeFileCommand.Execute(null);
        await SettleAsync(root, () => harness.ViewModel.Document!.Primary.Rows.Any(row => row.Kind == DiffRowKind.Gap) && scrolled.HasLayout);

        Assert.Contains(FirstChange, LinesOnScreen(host));
        Assert.InRange(LinesOnScreen(host).Min(), topLine - 1, FirstChange);

        harness.ViewModel.ToggleWholeFileCommand.Execute(null);
        await SettleAsync(root, () => harness.ViewModel.Document!.Primary.Rows.All(row => row.Kind != DiffRowKind.Gap) && scrolled.HasLayout);

        Assert.Contains(FirstChange, LinesOnScreen(host));
        Assert.Equal(offsetBefore, scrolled.ScrollTop, Tolerance + 20);
    });

    [Fact]
    public Task A_view_scrolled_far_down_stays_on_the_same_lines_when_the_unchanged_regions_close() => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await OpenAsync(harness, DiffViewMode.Inline);
        DiffTextPane pane = host.PrimaryPane!;
        int rowOfSecondChange = Array.FindIndex(pane.Model!.Rows, row => row.Kind == DiffRowKind.Code && row.NewLineNumber == SecondChange);
        pane.ScrollTopTo(pane.TextArea.TextView.GetVisualTopByDocumentLine(rowOfSecondChange + 1) - (Height / 2));
        await SettleAsync(root, () => LinesOnScreen(host).Contains(SecondChange));

        harness.ViewModel.ToggleWholeFileCommand.Execute(null);
        await SettleAsync(root, () => harness.ViewModel.Document!.Primary.Rows.Any(row => row.Kind == DiffRowKind.Gap) && pane.HasLayout);

        Assert.Contains(SecondChange, LinesOnScreen(host));
    });
}
