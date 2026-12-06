using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Tests for the length guard: a file with more lines than the whole-file limit opens collapsed with a quiet note, and the button opens it on demand.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffWholeFileGuardTests : IDisposable
{
    private const string Note = "Large file: unchanged regions collapsed";
    private const int ChangeEvery = 50_000;
    private const int Context = 3;
    private const int WaitMilliseconds = 20;
    private const int WaitRounds = 500;
    private const double Tolerance = 0.5;

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffWholeFileGuardTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private DiffViewModel Vm => harness.ViewModel;

    // A hunk of three lines of context around every fifty-thousandth line.
    private static DiffFile Hunks(int fileLines)
    {
        var text = new StringBuilder();
        text.Append("diff --git a/f.txt b/f.txt\nindex 1111111..2222222 100644\n--- a/f.txt\n+++ b/f.txt\n");

        for (int change = ChangeEvery; change <= fileLines - Context; change += ChangeEvery)
        {
            int first = change - Context;
            text.Append($"@@ -{first},{(2 * Context) + 1} +{first},{(2 * Context) + 1} @@\n");

            for (int line = first; line < change; line++)
            {
                text.Append($" line {line}\n");
            }

            text.Append($"-old {change}\n+new {change}\n");

            for (int line = change + 1; line <= change + Context; line++)
            {
                text.Append($" line {line}\n");
            }
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    private async Task OpenAsync(int fileLines)
    {
        harness.Diffs.Response = Hunks(fileLines);
        harness.Contents.Sides[DiffSide.New] = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, fileLines).Select(i => $"line {i}\n")));
        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);
    }

    private async Task UntilAsync(Func<bool> condition)
    {
        for (int round = 0; round < WaitRounds && !condition(); round++)
        {
            await Task.Delay(WaitMilliseconds);
        }

        Assert.True(condition(), "The view model did not reach the expected state in time.");
    }

    private static int Gaps(DiffDocumentModel? document)
    {
        return document?.Primary.Rows.Count(row => row.Kind == DiffRowKind.Gap) ?? 0;
    }

    private bool IsShownWhole()
    {
        return Vm.IsWholeFile && Vm.Document is { } document && Gaps(document) == 0 && document.Primary.Rows.Length >= Vm.Source!.Hunks.Length;
    }

    [Fact]
    public async Task A_file_with_one_line_more_than_the_limit_opens_collapsed_with_a_quiet_note()
    {
        await OpenAsync(DiffSettings.WholeFileMaxLines + 1);
        await UntilAsync(() => Vm.IsLargeFileCollapsed);

        Assert.False(Vm.IsWholeFile);
        Assert.Equal(Note, Vm.LargeFileNote);
        Assert.Equal("Show whole file", Vm.WholeFileToolTip);
        Assert.True(Gaps(Vm.Document) > 0);
        Assert.Equal(Vm.Source!.Hunks.Length, Vm.Document!.Primary.Rows.Count(row => row.Kind == DiffRowKind.HunkHeader));
    }

    [Fact]
    public async Task A_file_with_exactly_the_limit_in_lines_opens_whole_without_a_note()
    {
        await OpenAsync(DiffSettings.WholeFileMaxLines);
        await UntilAsync(IsShownWhole);

        Assert.False(Vm.IsLargeFileCollapsed);
        Assert.Null(Vm.LargeFileNote);
        Assert.Equal(Vm.Source!.Hunks.Length, Vm.Document!.Primary.Rows.Count(row => row.Kind == DiffRowKind.HunkHeader));
    }

    [Fact]
    public async Task The_button_opens_a_long_file_whole_on_demand_and_the_file_stays_open_through_a_reload()
    {
        await OpenAsync(DiffSettings.WholeFileMaxLines + 1);
        await UntilAsync(() => Vm.IsLargeFileCollapsed);

        Vm.ToggleWholeFileCommand.Execute(null);
        await UntilAsync(IsShownWhole);

        Assert.False(Vm.IsLargeFileCollapsed);
        Assert.Null(Vm.LargeFileNote);
        Assert.Equal("Collapse unchanged regions", Vm.WholeFileToolTip);
        Assert.Equal(1, harness.Contents.Reads);

        Vm.Source = Hunks(DiffSettings.WholeFileMaxLines + 1) with { OldPath = "reloaded" };
        await UntilAsync(IsShownWhole);

        Vm.ToggleWholeFileCommand.Execute(null);

        Assert.False(Vm.IsWholeFile);
        Assert.Null(Vm.LargeFileNote);
        Assert.True(Gaps(Vm.Document) > 0);
    }

    [Fact]
    public async Task A_short_file_never_gets_the_note_even_when_its_view_asks_for_the_whole_file()
    {
        await harness.LoadAsync(harness.Unstaged);
        await UntilAsync(() => Vm.IsWholeFile && Gaps(Vm.Document) == 0 && Vm.Document is not null);

        Assert.False(Vm.IsLargeFileCollapsed);
        Assert.Null(Vm.LargeFileNote);
    }

    [Fact]
    public Task The_header_shows_the_note_on_the_row_while_a_long_file_stays_collapsed() => wpf.RunAsync(async () =>
    {
        await OpenAsync(DiffSettings.WholeFileMaxLines + 1);
        await UntilAsync(() => Vm.IsLargeFileCollapsed);
        var view = new DiffView { DataContext = Vm };
        view.Measure(new Size(1000, 300));
        view.Arrange(new Rect(0, 0, 1000, 300));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        view.UpdateLayout();
        var note = (TextBlock)view.FindName("LargeFileNote");
        var header = (Border)((Grid)view.Content).Children[0];
        Rect rect = note.TransformToAncestor(header).TransformBounds(new Rect(0, 0, note.ActualWidth, note.ActualHeight));
        double rowCentre = header.Padding.Top + ((header.ActualHeight - header.BorderThickness.Bottom - header.Padding.Top - header.Padding.Bottom) / 2);

        Assert.Equal(Visibility.Visible, note.Visibility);
        Assert.Equal(Note, note.Text);
        Assert.Equal(rowCentre, rect.Top + (rect.Height / 2), Tolerance);

        Vm.ToggleWholeFileCommand.Execute(null);

        Assert.Equal(Visibility.Collapsed, note.Visibility);
    });
}
