using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Builds the diff view on the shared WPF dispatcher without ever showing a window, and checks what it holds.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffViewUiTests : IDisposable
{
    private const double Width = 1000;
    private const double TallHeight = 600;
    private const double ShortHeight = 160;

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffViewUiTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(UIElement element, double height)
    {
        element.Measure(new Size(Width, height));
        element.Arrange(new Rect(0, 0, Width, height));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }

    private static DiffTextHost HostOf(DiffView view)
    {
        return (DiffTextHost)view.FindName("TextHost");
    }

    private async Task<DiffView> CreateLoadedViewAsync(DiffViewMode mode)
    {
        harness.ViewModel.Mode = mode;
        await harness.LoadAsync(harness.Unstaged);
        return new DiffView { DataContext = harness.ViewModel };
    }

    private DiffView CreateView(DiffViewMode mode)
    {
        harness.ViewModel.Mode = mode;
        harness.ViewModel.Source = DiffSamples.TwoHunks();
        return new DiffView { DataContext = harness.ViewModel };
    }

    [Fact]
    public Task A_split_diff_builds_two_panes_with_the_document_text() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        DiffView view = CreateView(DiffViewMode.Split);

        await LayOutAsync(view, TallHeight);

        DiffTextHost host = HostOf(view);
        DiffDocumentModel document = harness.ViewModel.Document!;
        Assert.Equal(document.Primary.Text, host.PrimaryPane!.Document.Text);
        Assert.Equal(document.Secondary!.Text, host.SecondaryPane!.Document.Text);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task Switching_to_inline_leaves_one_pane_and_switching_back_restores_two() => wpf.RunAsync(async () =>
    {
        DiffView view = CreateView(DiffViewMode.Split);
        await LayOutAsync(view, TallHeight);
        DiffTextHost host = HostOf(view);

        harness.ViewModel.SetModeCommand.Execute(DiffViewMode.Inline);
        await LayOutAsync(view, TallHeight);
        Assert.Null(host.SecondaryPane);
        Assert.Equal(harness.ViewModel.Document!.Primary.Text, host.PrimaryPane!.Document.Text);

        harness.ViewModel.SetModeCommand.Execute(DiffViewMode.Split);
        await LayOutAsync(view, TallHeight);
        Assert.NotNull(host.SecondaryPane);
    });

    [Fact]
    public Task The_overlay_puts_one_control_on_each_visible_hunk_and_collapsed_row() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.IsStagingMode = true;
        harness.ViewModel.StagingSide = DiffStagingSide.Unstaged;
        DiffView view = CreateView(DiffViewMode.Inline);

        await LayOutAsync(view, TallHeight);

        DiffRowActionLayer layer = HostOf(view).ActionLayer!;
        var hunks = layer.Children.OfType<DiffHunkRowView>().Where(v => v.Visibility == Visibility.Visible).ToList();
        var gaps = layer.Children.OfType<DiffGapRowView>().Where(v => v.Visibility == Visibility.Visible).ToList();
        Assert.Equal(2, hunks.Count);
        Assert.Single(gaps);
        Assert.Equal([0, 1], hunks.Select(v => ((DiffHunkRowItem)v.DataContext).HunkIndex).Order());
    });

    [Fact]
    public Task Only_the_visible_rows_get_overlay_controls_however_long_the_diff_is() => wpf.RunAsync(async () =>
    {
        DiffView view = await CreateLoadedViewAsync(DiffViewMode.Inline);
        await harness.ViewModel.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.All));
        await LayOutAsync(view, ShortHeight);

        DiffRowActionLayer layer = HostOf(view).ActionLayer!;

        Assert.True(layer.Children.Count <= 4);
    });

    [Fact]
    public Task Word_highlights_are_computed_only_for_the_lines_that_are_drawn() => wpf.RunAsync(async () =>
    {
        const int Pairs = 2000;
        var cache = new DiffWordDiffCache();

        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.ModifiedPairs(Pairs), TallHeight, DiffGutterKind.Inline, cache);

        int visible = pane.TextArea.TextView.VisualLines.Count;
        Assert.InRange(cache.Count, 1, visible);
        Assert.True(visible < Pairs);
    });

    [Fact]
    public Task Word_highlights_can_be_turned_off_in_settings() => wpf.RunAsync(async () =>
    {
        harness.Settings.Update<DiffSettings>(s => s with { WordDiff = false });
        harness.ViewModel.AttachToSettings();
        DiffView view = CreateView(DiffViewMode.Inline);
        await LayOutAsync(view, TallHeight);
        DiffTextPane pane = HostOf(view).PrimaryPane!;

        VisualLine removed = pane.TextArea.TextView.GetOrConstructVisualLine(pane.Document.GetLineByNumber(3));

        Assert.DoesNotContain(removed.Elements, e => ReferenceEquals(e.TextRunProperties.BackgroundBrush, pane.RemovedWordBrush));
    });

    [Fact]
    public Task The_two_split_panes_scroll_together() => wpf.RunAsync(async () =>
    {
        DiffView view = await CreateLoadedViewAsync(DiffViewMode.Split);
        await harness.ViewModel.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.All));
        await LayOutAsync(view, ShortHeight);
        DiffTextHost host = HostOf(view);

        host.PrimaryPane!.ScrollToVerticalOffset(60);
        await LayOutAsync(view, ShortHeight);

        Assert.Equal(host.PrimaryPane.VerticalOffset, host.SecondaryPane!.VerticalOffset);
    });

    [Fact]
    public Task Next_change_scrolls_to_the_second_change_when_the_diff_is_taller_than_the_view() => wpf.RunAsync(async () =>
    {
        DiffView view = await CreateLoadedViewAsync(DiffViewMode.Inline);
        await harness.ViewModel.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.All));
        await LayOutAsync(view, ShortHeight);
        DiffTextHost host = HostOf(view);
        double start = host.PrimaryPane!.VerticalOffset;

        harness.ViewModel.NextChangeCommand.Execute(null);
        harness.ViewModel.NextChangeCommand.Execute(null);
        await LayOutAsync(view, ShortHeight);

        Assert.True(host.PrimaryPane.VerticalOffset > start);
    });

    [Fact]
    public Task Rendering_paints_the_row_tints_and_the_gutter_numbers_of_the_visible_rows() => wpf.RunAsync(async () =>
    {
        DiffView view = CreateView(DiffViewMode.Inline);

        await LayOutAsync(view, TallHeight);

        DiffTextPane pane = HostOf(view).PrimaryPane!;
        Assert.Equal(7, pane.Renderer.DrawnTints);
        Assert.Equal(8, pane.Gutter.DrawnRows);
    });

    [Fact]
    public Task The_gutter_shows_old_and_new_numbers_inline_and_one_column_when_split() => wpf.RunAsync(async () =>
    {
        DiffView inline = CreateView(DiffViewMode.Inline);
        await LayOutAsync(inline, TallHeight);
        double inlineWidth = HostOf(inline).PrimaryPane!.Gutter.DesiredSize.Width;

        DiffView split = CreateView(DiffViewMode.Split);
        await LayOutAsync(split, TallHeight);
        double splitWidth = HostOf(split).PrimaryPane!.Gutter.DesiredSize.Width;

        Assert.True(inlineWidth > splitWidth);
        Assert.True(splitWidth > 0);
    });

    [Fact]
    public Task A_gutter_click_on_a_change_row_selects_that_line_in_staging_mode() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.IsStagingMode = true;
        harness.ViewModel.StagingSide = DiffStagingSide.Unstaged;
        DiffView view = CreateView(DiffViewMode.Inline);
        await LayOutAsync(view, TallHeight);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        DiffRow addedRow = pane.Model!.Rows[3];

        pane.RaiseRowClicked(new DiffRowClick(addedRow, false));

        Assert.True(harness.ViewModel.Selection.Contains(addedRow.HunkIndex, addedRow.LineIndex));
        Assert.True(pane.Selection.Contains(addedRow.HunkIndex, addedRow.LineIndex));
    });

    [Fact]
    public Task A_twenty_thousand_line_diff_draws_only_the_visible_lines() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Mode = DiffViewMode.Split;
        harness.ViewModel.Source = DiffSamples.LargeFullContext(20_000);
        var view = new DiffView { DataContext = harness.ViewModel };

        await LayOutAsync(view, TallHeight);

        DiffTextHost host = HostOf(view);
        Assert.True(host.PrimaryPane!.Document.LineCount > 20_000);
        Assert.InRange(host.PrimaryPane.TextArea.TextView.VisualLines.Count, 1, 100);
        Assert.InRange(host.SecondaryPane!.TextArea.TextView.VisualLines.Count, 1, 100);
        Assert.True(host.ActionLayer!.Children.Count <= 4);
    });

    [Fact]
    public Task A_refresh_that_changes_the_diff_of_the_same_file_keeps_the_scroll_position() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.IsReadOnly = true;
        harness.ViewModel.Mode = DiffViewMode.Inline;
        harness.Diffs.Response = DiffSamples.LargeFullContext(2_000);
        await harness.ViewModel.LoadAsync(harness.Unstaged, CancellationToken.None);
        var view = new DiffView { DataContext = harness.ViewModel };
        await LayOutAsync(view, ShortHeight);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        pane.ScrollToVerticalOffset(600);
        await LayOutAsync(view, ShortHeight);
        double before = pane.VerticalOffset;

        harness.Diffs.Response = DiffSamples.LargeFullContext(2_001);
        await harness.ViewModel.LoadAsync(harness.Unstaged, CancellationToken.None);
        await LayOutAsync(view, ShortHeight);

        Assert.True(before > 100, "The test must scroll away from the first change first.");
        Assert.InRange(pane.VerticalOffset, before - 1, before + 1);
    });

    [Fact]
    public Task A_lone_carriage_return_in_a_line_keeps_the_editor_lines_and_the_rows_in_step() => wpf.RunAsync(async () =>
    {
        string text = DiffTestKit.Join(
            "diff --git a/c.txt b/c.txt",
            "index 1..2 100644",
            "--- a/c.txt",
            "+++ b/c.txt",
            "@@ -1,3 +1,3 @@",
            " first",
            "-mid\rdle",
            "+mid\rdle changed",
            " last");
        harness.ViewModel.Mode = DiffViewMode.Inline;
        harness.ViewModel.Source = DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();
        var view = new DiffView { DataContext = harness.ViewModel };

        await LayOutAsync(view, TallHeight);

        DiffTextPane pane = HostOf(view).PrimaryPane!;
        Assert.Equal(pane.Model!.Rows.Length, pane.Document.LineCount);
        Assert.Equal(pane.Model.Rows.Length, pane.Gutter.DrawnRows + 1);
    });

    [Fact]
    public Task The_ruler_gets_one_mark_per_change_run() => wpf.RunAsync(async () =>
    {
        DiffView view = CreateView(DiffViewMode.Inline);
        await LayOutAsync(view, TallHeight);

        Assert.Equal(2, harness.ViewModel.Document!.Marks.Count);
        Assert.True(HostOf(view).Children.OfType<DiffOverviewRuler>().Any());
    });

    [Fact]
    public Task Syntax_colouring_uses_the_theme_tokens_for_a_known_extension() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = ProgramDiff();
        DiffView view = new() { DataContext = harness.ViewModel };
        await LayOutAsync(view, TallHeight);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        int keywordLine = Array.FindIndex(pane.Model!.Texts, t => t.Contains("namespace", StringComparison.Ordinal)) + 1;

        VisualLine line = pane.TextArea.TextView.GetOrConstructVisualLine(pane.Document.GetLineByNumber(keywordLine));

        var keyword = (Brush)Application.Current.FindResource("SyntaxKeywordBrush");
        Assert.Contains(line.Elements, e => ReferenceEquals(e.TextRunProperties.ForegroundBrush, keyword));
    });

    [Fact]
    public Task An_image_diff_decodes_both_sides_and_switches_modes() => wpf.RunAsync(async () =>
    {
        harness.Contents.Sides[DiffSide.Old] = Png(Colors.Red);
        harness.Contents.Sides[DiffSide.New] = Png(Colors.Blue);
        harness.Diffs.Response = DiffSamples.Empty() with { Path = "logo.png", IsBinary = true, OldSize = 100, NewSize = 120 };
        await harness.ViewModel.LoadAsync(harness.Unstaged with { Path = "logo.png" }, CancellationToken.None);
        DiffView view = new() { DataContext = harness.ViewModel };

        await LayOutAsync(view, TallHeight);
        for (int i = 0; i < 50 && !harness.ViewModel.HasBothImages; i++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(DiffViewState.Image, harness.ViewModel.State);
        Assert.True(harness.ViewModel.HasBothImages);
        Assert.True(harness.ViewModel.IsSideBySide);
        Assert.Contains("1 × 1", harness.ViewModel.OldImageCaption, StringComparison.Ordinal);

        harness.ViewModel.SetImageModeCommand.Execute(DiffImageMode.Swipe);
        Assert.True(harness.ViewModel.IsSwipe);
        Assert.True(harness.ViewModel.ShowBlend);
        harness.ViewModel.SetImageModeCommand.Execute(DiffImageMode.OnionSkin);
        Assert.True(harness.ViewModel.IsOnionSkin);
        await LayOutAsync(view, TallHeight);
    });

    [Fact]
    public Task A_binary_non_image_shows_a_message_and_no_panes() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = DiffSamples.Empty() with { Path = "data.bin", IsBinary = true, OldSize = 5, NewSize = 8 };
        var view = new DiffView { DataContext = harness.ViewModel };

        await LayOutAsync(view, TallHeight);

        Assert.Equal(DiffViewState.Binary, harness.ViewModel.State);
        Assert.Null(HostOf(view).PrimaryPane);
    });

    [Fact]
    public Task Clearing_the_source_empties_the_panes() => wpf.RunAsync(async () =>
    {
        DiffView view = CreateView(DiffViewMode.Split);
        await LayOutAsync(view, TallHeight);

        harness.ViewModel.Source = null;
        await LayOutAsync(view, TallHeight);

        Assert.Equal(string.Empty, HostOf(view).PrimaryPane!.Document.Text);
    });

    private static DiffFile ProgramDiff()
    {
        string text = DiffTestKit.Join(
            "diff --git a/Program.cs b/Program.cs",
            "index 1..2 100644",
            "--- a/Program.cs",
            "+++ b/Program.cs",
            "@@ -1,3 +1,3 @@",
            " using System;",
            "-namespace Old;",
            "+namespace New;",
            " class A { }");
        return DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();
    }

    private static byte[] Png(Color color)
    {
        var pixel = new byte[] { color.B, color.G, color.R, color.A };
        BitmapSource source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixel, 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
