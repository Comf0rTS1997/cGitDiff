using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using cGitDiff.Core.Diff;
using cGitDiff.History;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryPageLayoutTests
{
    [Fact]
    public Task The_header_wears_the_shared_page_header_and_the_toggles_are_shared_segments() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);

        var header = FindAll<Border>(page).First(border => ReferenceEquals(border.Style, Resource("PageHeaderStyle")));
        var segments = FindAll<RadioButton>(header).ToList();
        var pickaxe = FindAll<ToggleButton>(header).Single(toggle => Equals(toggle.Content, "-S"));

        Assert.Equal(4, segments.Count);
        Assert.All(segments, segment => Assert.Same(Resource("SegRadioStyle"), segment.Style));
        Assert.Same(Resource("SegStyle"), pickaxe.Style);
        Assert.Single(FindAll<Wpf.Ui.Controls.Button>(header), button => ReferenceEquals(button.Style, Resource("IbStyle")));
    });

    [Fact]
    public Task The_column_header_wears_the_shared_table_header() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);

        Border table = FindAll<Border>(page).First(border => ReferenceEquals(border.Style, Resource("TableHeaderStyle")));

        Assert.Equal((double)Resource("TableHeaderHeight"), table.ActualHeight);
        Assert.Equal(["Graph", "Message", "Author", "Date", "SHA"], FindAll<System.Windows.Controls.TextBlock>(table).Select(text => text.Text).ToArray());
    });

    [Fact]
    public Task A_commit_row_shows_an_avatar_for_its_author_and_the_uncommitted_row_does_not() => wpf.RunAsync(async () =>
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

        var avatar = (ContentControl)template.FindName("AuthorAvatar", commit);

        Assert.Same(Resource("AvatarTemplate"), avatar.ContentTemplate);
        Assert.Equal(((HistoryRowViewModel)host.Model.Rows[1]!).AuthorName, avatar.Content);
        Assert.Equal(Visibility.Visible, avatar.Visibility);
        Assert.Equal(Visibility.Collapsed, ((ContentControl)template.FindName("AuthorAvatar", uncommitted)).Visibility);
    });

    [Theory]
    [InlineData(HistoryRefPillKind.CurrentBranch, "AccentBrush", "OnAccentBrush")]
    [InlineData(HistoryRefPillKind.LocalBranch, "AccentSoftBrush", "AccentTextBrush")]
    [InlineData(HistoryRefPillKind.RemoteBranch, "SelBrush", "T2Brush")]
    [InlineData(HistoryRefPillKind.OtherWorktree, "WarnSoftBrush", "WarnBrush")]
    public Task A_ref_pill_takes_its_colours_from_the_demo_tokens(HistoryRefPillKind kind, string fillKey, string textKey) => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        var page = new HistoryPage { DataContext = host.Model };
        var template = (DataTemplate)page.FindResource(new DataTemplateKey(typeof(HistoryRefPill)));
        var presenter = new ContentPresenter { Content = new HistoryRefPill(kind, "x", "x", "x", HistoryTestGraph.IdOf("c1")), ContentTemplate = template };
        await LayOutAsync(presenter);

        var pill = (Border)VisualTreeHelper.GetChild(presenter, 0);
        var label = (System.Windows.Controls.TextBlock)template.FindName("Label", presenter);

        AssertSameColour((SolidColorBrush)Resource(fillKey), pill.Background);
        AssertSameColour((SolidColorBrush)Resource(textKey), label.Foreground);
    });

    [Fact]
    public Task A_tag_pill_is_outlined_with_the_divider_and_not_filled() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        var page = new HistoryPage { DataContext = host.Model };
        var template = (DataTemplate)page.FindResource(new DataTemplateKey(typeof(HistoryRefPill)));
        var presenter = new ContentPresenter { Content = new HistoryRefPill(HistoryRefPillKind.Tag, "v1", "v1", "v1", HistoryTestGraph.IdOf("c1")), ContentTemplate = template };
        await LayOutAsync(presenter);

        var pill = (Border)VisualTreeHelper.GetChild(presenter, 0);

        AssertSameColour((SolidColorBrush)Resource("DividerBrush"), pill.BorderBrush);
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)pill.Background).Color);
    });

    [Fact]
    public Task The_details_pane_uses_the_shared_small_buttons_splitter_and_status_badge() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        host.Logs.Files.Add(new DiffFileChange("src/a.cs", null, DiffFileChangeStatus.Added, false, null, null, 1, 0));
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        var band = (Border)pane.FindName("TitleBand");
        var buttons = FindAll<Wpf.Ui.Controls.Button>(band).Concat(FindAll<Wpf.Ui.Controls.Button>((DependencyObject)pane.FindName("CommitHead"))).ToList();
        var files = (ListBox)pane.FindName("FilesList");
        var badge = FindAll<Border>(files).First(border => ReferenceEquals(border.Style, Resource("StatusBadgeStyle")));

        AssertSameColour((SolidColorBrush)Resource("HoverBrush"), band.Background);
        Assert.Equal(3, buttons.Count(button => ReferenceEquals(button.Style, Resource("BtnSmallStyle"))));
        Assert.Equal(3, buttons.Count(button => ReferenceEquals(button.Style, Resource("IbSmStyle"))));
        Assert.Same(Resource("PaneSplitterStyle"), FindAll<GridSplitter>(pane).Single().Style);
        Assert.Equal("A", badge.Tag);
        AssertSameColour((SolidColorBrush)Resource("OkSoftBrush"), badge.Background);
        Assert.Single(host.Details.Files);
    });

    [Fact]
    public Task The_details_meta_line_starts_with_the_avatar_of_the_author() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        var avatar = FindAll<ContentControl>((DependencyObject)pane.FindName("CommitHead")).First(control => ReferenceEquals(control.ContentTemplate, Resource("AvatarTemplate")));

        Assert.False(string.IsNullOrEmpty(host.Details.AuthorName));
        Assert.Equal(host.Details.AuthorName, avatar.Content);
    });

    [Fact]
    public Task The_details_splitter_is_the_shared_invisible_strip() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);

        var splitter = (GridSplitter)page.FindName("DetailsSplitter");

        Assert.Same(Resource("PaneSplitterStyle"), splitter.Style);
        Assert.Equal((double)Resource("PaneSplitterWidth"), splitter.Height);
    });

    [Fact]
    public Task An_empty_history_shows_the_shared_empty_state_with_its_title() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(0));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await host.Model.LoadTask;
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);

        StackPanel empty = FindAll<StackPanel>(page).First(panel => ReferenceEquals(panel.Style, Resource("EmptyStatePanelStyle")));
        var title = FindAll<System.Windows.Controls.TextBlock>(empty).Single();

        Assert.True(host.Model.IsEmpty);
        Assert.Same(Resource("EmptyStateTitleStyle"), title.Style);
        Assert.Equal(host.Model.EmptyText, title.Text);
    });

    [Fact]
    public Task Checkout_and_cherry_pick_draw_the_commit_and_pick_strokes_of_the_demo() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        var buttons = FindAll<Wpf.Ui.Controls.Button>((DependencyObject)pane.FindName("CommitHead")).ToList();
        System.Windows.Shapes.Path StrokeOf(string label) => FindAll<System.Windows.Shapes.Path>(buttons.Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == label)).Single();

        Assert.Same(Resource("IconCommitGeometry"), StrokeOf("Checkout").Data);
        Assert.Same(Resource("IconPickGeometry"), StrokeOf("Cherry-pick").Data);
        Assert.Same(Resource("PathIconSmStyle"), StrokeOf("Checkout").Style);
        Assert.Equal(SymbolRegular.ArrowUndo24, Assert.IsType<SymbolIcon>(buttons.Single(button => Equals(button.Content, "Revert")).Icon).Symbol);
    });

    [Fact]
    public Task The_commit_count_shows_in_the_graph_view_only() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        var count = (System.Windows.Controls.TextBlock)page.FindName("CountText");
        Assert.Equal(Visibility.Visible, count.Visibility);

        host.Model.GlobalContent = new object();
        host.Model.ViewKind = HistoryViewKind.Global;
        await LayOutAsync(page);

        Assert.False(host.Model.IsGraphShown);
        Assert.Equal(Visibility.Collapsed, count.Visibility);
    });

    private static object Resource(string key)
    {
        return Application.Current.FindResource(key);
    }

    private static void AssertSameColour(SolidColorBrush expected, Brush? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Color, ((SolidColorBrush)actual!).Color);
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }
}
