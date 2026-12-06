using System.Windows;
using System.Windows.Controls;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the ui-b rows of the diff that needed the shared styles or finished late: UI-B-38 and the rest of phase B.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffUiBPhaseBTests : IDisposable
{
    private const double Viewport = 300;
    private const int InsideMark = 3;
    private const string OldText = "let value = 1;";
    private const string NewText = "let value = 2;";
    private const double BadgeWidth = 20;
    private const double StatsWidth = 40;
    private const double NarrowHeader = 300;
    private const double WideHeader = 2000;
    private const double HeaderHeight = 30;
    private const double WidthTolerance = 0.5;
    private const double OneCharacter = 12;

    private readonly WpfAppFixture wpf;

    public DiffUiBPhaseBTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static DiffPaneModel ModifiedPair()
    {
        DiffRow[] rows =
        [
            new DiffRow(DiffRowKind.Code, DiffRowChange.Removed, 0, 0, 1, 0, 1),
            new DiffRow(DiffRowKind.Code, DiffRowChange.Added, 0, 1, 0, 1, 0),
        ];

        return new DiffPaneModel([OldText, NewText], rows);
    }

    // The changed word sits on the removed line, so its mark is the one drawn in the removed word colour.
    private static IReadOnlyList<RecordedShape> WordMarks(DiffTextPane pane)
    {
        return DrawingRecording.Of(pane.TextArea.TextView).PaintedWith(pane.RemovedWordBrush);
    }

    [Fact]
    public Task A_changed_word_is_marked_with_rounded_corners() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(ModifiedPair(), Viewport);

        RecordedShape mark = Assert.Single(WordMarks(pane));

        Assert.False(mark.Contains(mark.Bounds.TopLeft), "The corner of the mark's box should be cut off by the rounding.");
        Assert.True(mark.Contains(new Point(mark.Bounds.Left + InsideMark, mark.Bounds.Top + InsideMark)));
        Assert.Equal(2, pane.WordMarkRadius.TopLeft);
    });

    [Fact]
    public Task With_word_highlights_off_no_changed_word_is_marked() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(ModifiedPair(), Viewport);
        Assert.Single(WordMarks(pane));

        pane.WordDiffEnabled = false;
        pane.RedrawAll();
        await DiffPaneLayoutKit.LayOutAsync(pane, Viewport);

        Assert.Empty(WordMarks(pane));
    });

    private static (DiffHeaderPathPanel Panel, Border Badge, TextBlock Path, Border Stats) HeaderPanel(string path)
    {
        var badge = new Border { Width = BadgeWidth, Height = 10 };
        var pathText = new TextBlock { Text = path, TextTrimming = TextTrimming.CharacterEllipsis };
        var stats = new Border { Width = StatsWidth, Height = 10 };
        DiffHeaderPathPanel.SetIsShrinkable(pathText, true);
        var panel = new DiffHeaderPathPanel();
        panel.Children.Add(badge);
        panel.Children.Add(pathText);
        panel.Children.Add(stats);
        return (panel, badge, pathText, stats);
    }

    private static void LayOut(UIElement panel, double width)
    {
        panel.Measure(new Size(width, HeaderHeight));
        panel.Arrange(new Rect(0, 0, Math.Min(width, panel.DesiredSize.Width), HeaderHeight));
    }

    [Fact]
    public Task In_a_narrow_header_only_the_path_gives_way_and_the_counts_stay_whole() => wpf.RunAsync(() =>
    {
        (DiffHeaderPathPanel panel, Border badge, TextBlock path, Border stats) = HeaderPanel(new string('x', 400));

        LayOut(panel, NarrowHeader);

        Assert.Equal(BadgeWidth, badge.ActualWidth, WidthTolerance);
        Assert.Equal(StatsWidth, stats.ActualWidth, WidthTolerance);
        double room = NarrowHeader - BadgeWidth - StatsWidth;
        Assert.InRange(path.ActualWidth, room - OneCharacter, room);
        Assert.InRange(panel.DesiredSize.Width, NarrowHeader - OneCharacter, NarrowHeader);
        Assert.Equal(BadgeWidth + path.ActualWidth, stats.TranslatePoint(new Point(0, 0), panel).X, WidthTolerance);
    });

    [Fact]
    public Task In_a_wide_header_the_counts_follow_the_path_closely_instead_of_sitting_at_the_far_edge() => wpf.RunAsync(() =>
    {
        (DiffHeaderPathPanel panel, Border badge, TextBlock path, Border stats) = HeaderPanel("src/File.cs");

        LayOut(panel, WideHeader);

        Assert.Equal(BadgeWidth + path.DesiredSize.Width + StatsWidth, panel.DesiredSize.Width, WidthTolerance);
        Assert.Equal(BadgeWidth + path.DesiredSize.Width, stats.TranslatePoint(new Point(0, 0), panel).X, WidthTolerance);
        Assert.True(badge.ActualWidth > 0);
    });
}
