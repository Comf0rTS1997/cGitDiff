using System.Windows;
using System.Windows.Controls;
using cGitDiff.Core.History;
using cGitDiff.History;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryPageLayoutTests
{
    private const double DemoNodeCentre = 10;
    private const double DemoCellLeadWidth = 12;
    private const double DemoTitleBandHeight = 36;
    private const double DemoDetailsHeight = 340;
    private const double DemoAuthorBoxWidth = 140;
    private const double DemoAuthorBoxHeight = 28;
    private const double DemoRowFontSize = 13;
    private const double DemoPillIconSize = 11;

    [Fact]
    public Task The_graph_cell_puts_the_first_lane_at_ten_and_is_twelve_plus_fourteen_per_lane_wide() => wpf.RunAsync(() =>
    {
        var style = (Style)Application.Current.FindResource(typeof(HistoryGraphCell));
        var metrics = (HistoryGraphMetrics)style.Setters.OfType<Setter>().Single(setter => setter.Property == HistoryGraphCell.MetricsProperty).Value;

        Assert.Equal(DemoNodeCentre, metrics.Padding + (metrics.LaneWidth / 2));

        for (int lanes = 1; lanes <= 4; lanes++)
        {
            var cell = new HistoryGraphCell { Style = style, LaneCount = lanes, Height = LaneHeight() };
            cell.Measure(new Size(LayoutWidth, LayoutHeight));

            Assert.Equal(DemoCellLeadWidth + (metrics.LaneWidth * lanes), cell.DesiredSize.Width);
        }
    });

    [Fact]
    public Task The_history_sizes_match_the_demo() => wpf.RunAsync(() =>
    {
        Assert.Equal(DemoDetailsHeight, (double)Application.Current.FindResource("HistoryDetailsDefaultHeight"));
        Assert.Equal(DemoAuthorBoxWidth, (double)Application.Current.FindResource("HistoryAuthorBoxWidth"));
        Assert.Equal(DemoAuthorBoxHeight, (double)Application.Current.FindResource("HistoryAuthorBoxHeight"));
        Assert.Equal(DemoRowFontSize, (double)Application.Current.FindResource("HistoryRowFontSize"));
        Assert.Equal(DemoPillIconSize, (double)Application.Current.FindResource("HistoryPillIconSize"));
        Assert.Equal(DemoTitleBandHeight, (double)Application.Current.FindResource("HistoryDetailsTitleHeight"));
    });

    [Theory]
    [InlineData(HistoryRefPillKind.CurrentBranch, "Checkmark24")]
    [InlineData(HistoryRefPillKind.DetachedHead, "Checkmark24")]
    [InlineData(HistoryRefPillKind.Tag, "Tag24")]
    [InlineData(HistoryRefPillKind.RemoteBranch, "Cloud24")]
    [InlineData(HistoryRefPillKind.OtherWorktree, "TabDesktopMultiple24")]
    [InlineData(HistoryRefPillKind.BisectGood, "Checkmark24")]
    [InlineData(HistoryRefPillKind.BisectBad, "Dismiss24")]
    [InlineData(HistoryRefPillKind.BisectFirstBad, "Dismiss24")]
    [InlineData(HistoryRefPillKind.BisectTesting, "BranchCompare24")]
    [InlineData(HistoryRefPillKind.LocalBranch, null)]
    [InlineData(HistoryRefPillKind.BisectSkipped, null)]
    public Task A_ref_pill_shows_the_glyph_of_its_kind(HistoryRefPillKind kind, string? symbol) => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        var page = new HistoryPage { DataContext = host.Model };
        var template = (DataTemplate)page.FindResource(new DataTemplateKey(typeof(HistoryRefPill)));
        var pill = new HistoryRefPill(kind, "x", "x", "x", HistoryTestGraph.IdOf("c1"));
        var presenter = new ContentPresenter { Content = pill, ContentTemplate = template };
        await LayOutAsync(presenter);
        var glyph = (SymbolIcon)template.FindName("Glyph", presenter);

        if (symbol is null)
        {
            Assert.Equal(Visibility.Collapsed, glyph.Visibility);
            return;
        }

        Assert.Equal(Visibility.Visible, glyph.Visibility);
        Assert.Equal(symbol, glyph.Symbol.ToString());
        Assert.Equal(DemoPillIconSize, glyph.FontSize);
    });

    [Fact]
    public Task The_uncommitted_row_shows_a_changes_glyph_and_the_commit_rows_do_not() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Status.Changes = 2;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.LeadingRows == 1);
        var page = new HistoryPage { DataContext = host.Model };
        var template = (DataTemplate)page.FindResource(new DataTemplateKey(typeof(HistoryRowViewModel)));

        var uncommitted = new ContentPresenter { Content = host.Model.Rows[0], ContentTemplate = template };
        var commit = new ContentPresenter { Content = host.Model.Rows[1], ContentTemplate = template };
        await LayOutAsync(uncommitted);
        await LayOutAsync(commit);

        Assert.Equal(Visibility.Visible, ((SymbolIcon)template.FindName("UncommittedGlyph", uncommitted)).Visibility);
        Assert.Equal(Visibility.Collapsed, ((SymbolIcon)template.FindName("UncommittedGlyph", commit)).Visibility);
    });

    [Fact]
    public Task The_details_title_band_is_thirty_six_high_tinted_and_ends_in_a_divider() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        var pane = new HistoryDetailsPane { DataContext = host.Details };

        await LayOutAsync(pane);

        var band = (Border)pane.FindName("TitleBand");
        Assert.Equal(DemoTitleBandHeight, band.ActualHeight);
        Assert.NotNull(band.Background);
        Assert.Equal(1, band.BorderThickness.Bottom);
        Assert.Equal("c3", FindDescendant<System.Windows.Controls.TextBlock>(band)!.Text);
    });

    [Fact]
    public Task A_comparison_shows_the_count_with_open_in_compare_and_clear_and_hides_the_commit_head() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        await host.Details.ShowComparisonAsync(host.Repo, HistoryTestGraph.IdOf("c5"), HistoryTestGraph.IdOf("c2"));
        host.Details.CanClearComparison = false;
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        Assert.Equal(Visibility.Visible, ((UIElement)pane.FindName("ComparisonHead")).Visibility);
        Assert.Equal(Visibility.Collapsed, ((UIElement)pane.FindName("CommitHead")).Visibility);
        Assert.Equal("Open in Compare", ((Wpf.Ui.Controls.Button)pane.FindName("OpenInCompareButton")).Content);
        Assert.Equal(Visibility.Collapsed, ((UIElement)pane.FindName("ClearComparisonButton")).Visibility);

        host.Details.CanClearComparison = true;
        await LayOutAsync(pane);

        Assert.Equal(Visibility.Visible, ((UIElement)pane.FindName("ClearComparisonButton")).Visibility);
    });

    [Fact]
    public Task One_commit_shows_its_head_and_no_comparison_actions() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        var pane = new HistoryDetailsPane { DataContext = host.Details };

        await LayOutAsync(pane);

        Assert.Equal(Visibility.Visible, ((UIElement)pane.FindName("CommitHead")).Visibility);
        Assert.Equal(Visibility.Collapsed, ((UIElement)pane.FindName("ComparisonHead")).Visibility);
    });
}
