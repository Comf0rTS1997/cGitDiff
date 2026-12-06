using cGitDiff.AppModes;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalViewModelTests
{
    private const double PlainZoom = 0.4;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalViewModelTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task The_map_opens_at_100_percent_centred_on_head_with_the_uncommitted_node_and_a_legend() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        host.Inner.Status.Changes = 3;

        await host.LoadAsync();

        HistoryGlobalViewModel model = host.Model;
        Assert.Equal(1, model.Camera.Zoom);
        (double x, double y) = host.PositionOf(head);
        Assert.Equal(1200 / 2, x, 0.5);
        Assert.Equal(800 / 2, y, 0.5);
        Assert.False(model.IsLoading);
        Assert.False(model.IsEmpty);
        Assert.Contains(model.Legend, item => item.Kind == HistoryGlobalLegendKind.Default && item.Tooltip.StartsWith("main default", StringComparison.Ordinal));
        Assert.Contains(model.Legend, item => item.Kind == HistoryGlobalLegendKind.Current);
        Assert.Contains(model.Legend, item => item.Kind == HistoryGlobalLegendKind.Stash);
        Assert.Contains(model.Legend, item => item.Kind == HistoryGlobalLegendKind.Lost);
        await HistoryGlobalTestHost.WaitUntilAsync(() => model.Layout!.Uncommitted.Count == 3);
        await HistoryGlobalTestHost.WaitUntilAsync(() => model.Legend.Any(item => item.Kind == HistoryGlobalLegendKind.Uncommitted));
    });

    [Fact]
    public Task The_zoom_buttons_fit_and_refocus_drive_the_camera_and_the_zoom_text() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;

        model.ZoomInCommand.Execute(null);
        Assert.Equal("125%", model.ZoomText);

        model.FitAllCommand.Execute(null);
        Assert.True(model.IsFit);
        Assert.Equal(model.Camera.FitZoom, model.Camera.Zoom);

        model.RefocusCommand.Execute(null);
        Assert.Equal(1, model.Camera.Zoom);
        Assert.Equal(1200 / 2, host.PositionOf(head).X, 0.5);
        Assert.False(model.IsFit);
    });

    [Fact]
    public Task Clicking_a_node_selects_it_and_opens_the_details_while_a_drag_would_not() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(root);

        HistoryGlobalHit hit = host.Model.HitTest(x, y);
        host.Model.Click(hit, false);

        Assert.Equal(HistoryGlobalHitKind.Node, hit.Kind);
        Assert.True(host.Host.IsDetailsOpen);
        Assert.Equal(host.Model.Layout!.IdOf(host.Model.SelectedRow), root);
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Inner.Logs.DetailRequests.Contains(root));
    });

    [Fact]
    public Task Ctrl_clicking_a_second_node_shows_the_comparison_of_the_two() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        host.Model.Click(host.Model.HitTest(host.PositionOf(head).X, host.PositionOf(head).Y), false);

        host.Model.Click(host.Model.HitTest(host.PositionOf(root).X, host.PositionOf(root).Y), true);

        Assert.True(host.Model.ComparedRow >= 0);
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.Details.IsComparison);
        Assert.Equal(root, host.Host.Details.ComparisonFrom);
        Assert.Equal(head, host.Host.Details.ComparisonTo);
    });

    [Fact]
    public Task Double_clicking_a_node_opens_it_in_the_graph_view() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(head);

        host.Model.DoubleClick(host.Model.HitTest(x, y));

        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.GoneTo.Count == 1);
        Assert.Equal(HistoryViewKind.Graph, host.Host.ViewKind);
        Assert.Equal(head, host.Host.GoneTo[0]);
    });

    [Fact]
    public Task Double_clicking_a_commit_only_another_branch_reaches_widens_the_graph_scope_and_loads_it_before_going_there() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        GitObjectId other = AddOtherBranch(repo);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(other);

        host.Model.DoubleClick(host.Model.HitTest(x, y));

        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.GoneTo.Count == 1);
        Assert.Equal(["reload", "goto"], host.Host.Calls);
        Assert.Equal(HistoryScopeKind.AllRefs, host.Host.Scope);
        Assert.Equal(HistoryScopeKind.AllRefs, host.Host.ScopeWhenGoingTo);
        Assert.Equal(other, host.Host.GoneTo[0]);
        Assert.Equal(HistoryViewKind.Graph, host.Host.ViewKind);
    });

    [Fact]
    public Task Double_clicking_a_commit_only_the_reflog_keeps_opens_it_with_the_commit_as_an_extra_tip() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        GitObjectId lost = LostId(host);
        (double x, double y) = host.PositionOf(lost);

        host.Model.DoubleClick(host.Model.HitTest(x, y));

        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.GoneTo.Count == 1);
        Assert.Equal(["unreachable"], host.Host.Calls);
        Assert.Equal(lost, host.Host.GoneTo[0]);
        Assert.Equal(HistoryViewKind.Graph, host.Host.ViewKind);
    });

    [Fact]
    public Task Double_clicking_an_ancestor_of_head_or_with_every_ref_already_loaded_leaves_the_scope_alone() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out GitObjectId root);
        GitObjectId other = AddOtherBranch(repo);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(root);

        host.Model.DoubleClick(host.Model.HitTest(x, y));

        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.GoneTo.Count == 1);
        Assert.Equal(["goto"], host.Host.Calls);
        Assert.Equal(HistoryScopeKind.CurrentBranch, host.Host.Scope);

        host.Host.Calls.Clear();
        host.Host.Scope = HistoryScopeKind.AllRefs;
        (double otherX, double otherY) = host.PositionOf(other);

        host.Model.DoubleClick(host.Model.HitTest(otherX, otherY));

        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Host.GoneTo.Count == 2);
        Assert.Equal(["goto"], host.Host.Calls);
    });

    [Fact]
    public Task The_label_of_a_stash_opens_the_stash_menu_like_the_node_does() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        int stashRow = Enumerable.Range(0, host.Model.Layout!.RowCount).First(row => host.Model.Layout.Describe(row)!.Class == HistoryGlobalNodeClass.Stash);
        var stashPill = new HistoryGlobalPill(HistoryGlobalPillKind.Stash, "stash@{0}", string.Empty, "wip stash") { StashIndex = 0 };

        IReadOnlyList<MenuItemModel> menu = host.Model.BuildMenu(new HistoryGlobalHit(HistoryGlobalHitKind.Pill, stashRow, stashPill));

        Assert.Contains(menu, item => item.Header == "Pop");
        Assert.Contains(menu, item => item.Header.StartsWith("Drop", StringComparison.Ordinal));
    });

    [Fact]
    public Task Clicking_the_uncommitted_node_opens_the_changes_page_and_never_the_details() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        host.Inner.Status.Changes = 2;
        await host.LoadAsync();
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Uncommitted.Count == 2);
        int row = host.Model.Layout!.UncommittedRow;
        host.Model.Layout.TryGetPosition(row, out double worldX, out double worldY);

        host.Model.Click(host.Model.HitTest(host.Model.Camera.ScreenX(worldX), host.Model.Camera.ScreenY(worldY)), false);

        Assert.Equal(cGitDiff.Workspace.WorkspacePageKeys.Changes, host.Inner.Navigator.Navigations.Last().Key);
        Assert.False(host.Host.IsDetailsOpen);
    });

    [Fact]
    public Task A_clean_worktree_shows_no_uncommitted_node_and_the_first_change_makes_it_appear() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        host.Inner.Status.Changes = 0;
        await host.LoadAsync();
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = host.Model.Layout!.GetBounds();

        host.Model.Layout.QueryDetailed(bounds.Left - 100, bounds.Right + 100, true, list);

        Assert.DoesNotContain(list.Nodes.ToArray(), node => node.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.DoesNotContain(list.Labels.ToArray().SelectMany(label => label.Pills), pill => pill.Kind == HistoryGlobalPillKind.Uncommitted);
        Assert.DoesNotContain(host.Model.Legend, item => item.Kind == HistoryGlobalLegendKind.Uncommitted);

        host.Inner.Status.Changes = 4;
        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Uncommitted.Count == 4);

        host.Model.Layout.QueryDetailed(bounds.Left - 400, bounds.Right + 400, true, list);
        Assert.Contains(list.Nodes.ToArray(), node => node.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.Contains(list.Labels.ToArray().SelectMany(label => label.Pills), pill => pill.Text == "4 uncommitted");
    });

    [Fact]
    public Task The_search_counts_hits_steps_through_them_and_centres_each_one() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;

        model.SearchText = "two";
        await HistoryGlobalTestHost.WaitUntilAsync(() => model.HitText.Length > 0);

        Assert.Equal("2 matches", model.HitText);
        Assert.True(model.HasHits);

        model.NextHitCommand.Execute(null);
        Assert.Equal("1 of 2", model.HitText);
        Assert.True(model.SelectedRow >= 0);
        model.Layout!.TryGetPosition(model.SelectedRow, out double x, out _);
        Assert.Equal(1200 / 2, model.Camera.ScreenX(x), 0.5);

        model.NextHitCommand.Execute(null);
        model.NextHitCommand.Execute(null);
        Assert.Equal("1 of 2", model.HitText);

        model.PreviousHitCommand.Execute(null);
        Assert.Equal("2 of 2", model.HitText);

        model.SearchText = "no such text anywhere";
        await HistoryGlobalTestHost.WaitUntilAsync(() => model.HitText == "No matches");
        Assert.False(model.HasHits);

        model.ClearSearchCommand.Execute(null);
        await HistoryGlobalTestHost.WaitUntilAsync(() => model.HitText.Length == 0);
        Assert.False(model.HasHits);
    });

    [Fact]
    public Task Arrow_keys_move_the_selection_to_the_older_and_newer_commit() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        host.Model.FocusRow(host.Model.Layout!.HeadRow);
        int start = host.Model.SelectedRow;

        host.Model.MoveSelection(HistoryGlobalDirection.Older);

        Assert.True(host.Model.SelectedRow > start);
        host.Model.MoveSelection(HistoryGlobalDirection.Newer);
        Assert.Equal(start, host.Model.SelectedRow);
        Assert.Equal(head, host.Model.Layout.IdOf(start));
    });

    [Fact]
    public Task The_tooltip_names_the_commit_its_message_author_and_refs() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(head);

        host.Model.ShowTooltip(host.Model.HitTest(x, y));

        HistoryGlobalTooltip tip = Assert.IsType<HistoryGlobalTooltip>(host.Model.Tooltip);
        Assert.Equal(head.ToShortString(7), tip.Title);
        Assert.Equal("feature two", tip.Message);
        Assert.Contains(tip.Refs, reference => reference.Name == "feature" && reference.Kind == "branch");
        Assert.True(host.Model.HasTooltip);

        host.Model.HideTooltip();
        Assert.False(host.Model.HasTooltip);
    });

    [Fact]
    public Task The_tooltip_is_anchored_to_the_node_and_lists_each_ref_with_its_kind_and_a_separator() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        repo.Git("tag", "v2");
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(head);

        host.Model.ShowTooltip(host.Model.HitTest(x, y));

        Assert.Equal(x, host.Model.TooltipX, 0.5);
        Assert.True(host.Model.TooltipY < y);
        Assert.True(host.Model.TooltipBottom > y);
        IReadOnlyList<HistoryGlobalTooltipRef> refs = host.Model.Tooltip!.Refs;
        Assert.True(refs.Count >= 2);
        Assert.All(refs.Take(refs.Count - 1), reference => Assert.Equal(" · ", reference.Separator));
        Assert.Equal(string.Empty, refs[^1].Separator);
        Assert.Contains(refs, reference => reference.Kind == "tag" && reference.Name == "v2");
    });

    [Fact]
    public Task The_stash_tooltip_says_how_many_files_the_stash_changed() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalLayout layout = host.Model.Layout!;
        int row = Enumerable.Range(0, layout.RowCount).First(candidate => layout.Describe(candidate)!.Class == HistoryGlobalNodeClass.Stash);

        host.Model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, row, null));

        Assert.StartsWith("1 file · made on feature · click to look inside", host.Model.Tooltip!.Note);
    });

    [Fact]
    public Task The_uncommitted_tooltip_is_a_plain_title_with_the_counts_and_where_it_sits_on_top_of() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        host.Inner.Status.Changes = 3;
        await host.LoadAsync();
        HistoryGlobalLayout layout = host.Model.Layout!;
        int row = Enumerable.Range(0, layout.RowCount).First(candidate => layout.Describe(candidate)!.Class == HistoryGlobalNodeClass.Uncommitted);

        host.Model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, row, null));

        HistoryGlobalTooltip tip = host.Model.Tooltip!;
        Assert.False(tip.HasTitle);
        Assert.Equal("Uncommitted changes", tip.Message);
        Assert.Contains("staged", tip.Author);
        Assert.EndsWith($"on top of {head.ToShortString(7)}", tip.Author);
        Assert.Equal("Click to open Changes", tip.Note);
    });

    [Fact]
    public Task The_tooltip_of_a_lost_commit_says_the_reflog_keeps_it() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        int lostRow = Enumerable.Range(0, host.Model.Layout!.RowCount).First(row => host.Model.Layout.Describe(row)!.Class == HistoryGlobalNodeClass.Lost);

        host.Model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, lostRow, null));

        Assert.Contains("reflog", host.Model.Tooltip!.Note);
    });

    [Fact]
    public Task The_commit_menu_of_a_node_comes_from_the_history_menu_and_a_stash_node_has_its_own_actions() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(head);
        int stashRow = Enumerable.Range(0, host.Model.Layout!.RowCount).First(row => host.Model.Layout.Describe(row)!.Class == HistoryGlobalNodeClass.Stash);

        IReadOnlyList<MenuItemModel> commit = host.Model.BuildMenu(host.Model.HitTest(x, y));
        IReadOnlyList<MenuItemModel> stash = host.Model.BuildMenu(new HistoryGlobalHit(HistoryGlobalHitKind.Node, stashRow, null));

        Assert.Contains(commit, item => item.Header == "Checkout");
        Assert.Contains(stash, item => item.Header == "Pop");
        Assert.Contains(stash, item => item.Header == "Apply");
        Assert.Contains(stash, item => item.Header.StartsWith("Branch from stash", StringComparison.Ordinal));
        Assert.Contains(stash, item => item.Header.StartsWith("Drop", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_pill_keeps_its_ref_menu_and_the_stash_and_pill_menus_are_disabled_in_bisect_mode() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        int stashRow = Enumerable.Range(0, host.Model.Layout!.RowCount).First(row => host.Model.Layout.Describe(row)!.Class == HistoryGlobalNodeClass.Stash);
        var pill = new HistoryGlobalPill(HistoryGlobalPillKind.LocalBranch, "feature", "feature", "feature");
        host.Model.Layout.TryGetRow(head, out int headRow);

        IReadOnlyList<MenuItemModel> normal = host.Model.BuildMenu(new HistoryGlobalHit(HistoryGlobalHitKind.Pill, headRow, pill));
        host.Inner.Gate.SetMode(AppMode.Bisect);
        IReadOnlyList<MenuItemModel> inBisect = host.Model.BuildMenu(new HistoryGlobalHit(HistoryGlobalHitKind.Node, stashRow, null));
        IReadOnlyList<MenuItemModel> pillInBisect = host.Model.BuildMenu(new HistoryGlobalHit(HistoryGlobalHitKind.Pill, headRow, pill));

        Assert.NotNull(normal);
        Assert.NotEmpty(inBisect);
        Assert.All(inBisect.Where(item => !item.IsSeparator), item => Assert.False(item.IsEnabled));
        Assert.All(pillInBisect.Where(item => !item.IsSeparator), item => Assert.False(item.IsEnabled));
        Assert.All(inBisect.Concat(pillInBisect).Where(item => !item.IsSeparator), item => Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason));
    });

    [Fact]
    public Task A_bisect_range_marks_the_commits_and_adds_a_legend_entry() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        host.Inner.Bisect.Range.Add(head);
        host.Inner.Bisect.Range.Add(root);

        host.Inner.Bisect.Activate(true);
        await host.WaitAsync(() => host.Model.Layout!.GetLegendCounts().Bisect == 2);

        Assert.True(host.Model.IsBisecting);
        await host.WaitAsync(() => host.Model.Legend.Any(item => item.Kind == HistoryGlobalLegendKind.Bisect));
    });

    [Fact]
    public Task A_refs_change_without_new_commits_recolours_the_map_and_keeps_the_layout() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalLayout before = host.Model.Layout!;
        long version = before.HighlightVersion;
        repo.Git("tag", "late-tag");

        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.Refs);

        await HistoryGlobalTestHost.WaitUntilAsync(() => before.HighlightVersion > version);
        Assert.Same(before, host.Model.Layout);
    });

    [Fact]
    public Task A_new_commit_loads_the_history_again_and_keeps_the_selection() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        (double x, double y) = host.PositionOf(root);
        host.Model.Click(host.Model.HitTest(x, y), false);
        HistoryGlobalLayout before = host.Model.Layout!;
        repo.CommitFile("late.txt", "1", "late commit");

        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.Refs);

        await HistoryGlobalTestHost.WaitUntilAsync(() => !ReferenceEquals(host.Model.Layout, before) && host.Model.Layout!.IsComplete);
        Assert.True(host.Model.SelectedRow >= 0);
        Assert.Equal(root, host.Model.Layout!.IdOf(host.Model.SelectedRow));
    });

    [Fact]
    public Task A_new_stash_loads_the_history_again_so_the_stash_node_appears_beside_its_base() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalLayout before = host.Model.Layout!;
        int stashesBefore = before.Refs.Stashes.Count;
        repo.Write("a.txt", "dirty again");
        repo.Git("stash", "push", "-m", "second stash");

        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.Refs);

        await HistoryGlobalTestHost.WaitUntilAsync(() => !ReferenceEquals(host.Model.Layout, before) && host.Model.Layout!.IsComplete);
        Assert.Equal(stashesBefore + 1, host.Model.Layout!.Refs.Stashes.Count);
        Assert.Equal(stashesBefore + 1, host.Model.Layout.GetLegendCounts().Stash);
    });

    [Fact]
    public Task A_repository_without_commits_shows_the_empty_state() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = TempRepo.Init();
        using var host = new HistoryGlobalTestHost(repo);

        host.Model.Activate();
        await host.Model.LoadTask;

        Assert.True(host.Model.IsEmpty || host.Model.Layout is null);
        Assert.False(host.Model.IsLoading);
    });

    [Fact]
    public Task Bisect_marks_become_good_bad_skipped_and_testing_pills_on_the_nodes_through_the_label_strips() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out GitObjectId root);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        host.Inner.Bisect.Range.Add(head);
        host.Inner.Bisect.Marks[head] = BisectMark.Testing;
        host.Inner.Bisect.Marks[root] = BisectMark.Good;

        host.Inner.Bisect.Activate(true);
        await host.WaitAsync(() => BisectPillKinds(host).Count == 2);

        Assert.Equal([HistoryGlobalPillKind.BisectGood, HistoryGlobalPillKind.BisectTesting], BisectPillKinds(host).Order());

        host.Inner.Bisect.Marks[head] = BisectMark.Bad;
        host.Inner.Bisect.Activate(true);
        await host.WaitAsync(() => BisectPillKinds(host).Contains(HistoryGlobalPillKind.BisectBad));

        host.Inner.Bisect.Marks.Clear();
        host.Inner.Bisect.Activate(false);
        await host.WaitAsync(() => BisectPillKinds(host).Count == 0);
    });

    [Fact]
    public Task A_failed_load_shows_what_went_wrong_instead_of_an_empty_map() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        using var host = new HistoryGlobalTestHost(repo);
        string notARepository = TempDirectory.Create("global-not-a-repo");

        try
        {
            host.Inner.Workspace.Focus(new RepoContext(notARepository, Path.Combine(notARepository, ".git"), Path.Combine(notARepository, ".git"), true, "none"));

            host.Model.Activate();
            await host.Model.LoadTask;

            Assert.False(string.IsNullOrWhiteSpace(host.Model.LoadError));
            Assert.True(host.Model.HasLoadError);
            Assert.False(host.Model.IsEmpty);
            Assert.False(host.Model.IsLoading);
        }
        finally
        {
            TempDirectory.Delete(notARepository);
        }
    });

    [Fact]
    public Task Leaving_the_page_while_the_map_loads_ends_the_load_without_a_fault() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out _, out _);
        var host = new HistoryGlobalTestHost(repo);

        host.Model.Activate();
        host.Model.Dispose();
        await Task.WhenAny(host.Model.LoadTask, Task.Delay(TimeSpan.FromSeconds(15)));

        Assert.True(host.Model.LoadTask.IsCompleted);
        Assert.False(host.Model.LoadTask.IsFaulted);
        host.Inner.Dispose();
    });

    [Fact]
    public Task A_pill_stops_answering_clicks_once_zooming_out_hides_the_labels() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = BuildRepo(out GitObjectId head, out _);
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        Assert.True(model.Layout!.TryGetRow(head, out int row));
        (double X, double Y)? world = HistoryGlobalTestKit.FindPillPoint(model.Layout, row);
        Assert.NotNull(world);
        double screenX = model.Camera.ScreenX(world.Value.X);
        double screenY = model.Camera.ScreenY(world.Value.Y);
        Assert.Equal(HistoryGlobalHitKind.Pill, model.HitTest(screenX, screenY).Kind);

        model.Camera.ZoomAt(PlainZoom, screenX, screenY);

        Assert.False(HistoryGlobalLod.For(model.Camera.Zoom).ShowsLabels);
        Assert.NotEqual(HistoryGlobalHitKind.Pill, model.HitTest(screenX, screenY).Kind);
    });

    [Fact]
    public Task Opening_the_map_reads_the_refs_off_the_UI_thread() => wpf.RunAsync(async () =>
    {
        int uiThread = Environment.CurrentManagedThreadId;
        using TempRepo repo = BuildRepo(out _, out _);
        var refs = new ThreadRecordingRefService(new RepoRefService(repo.Context.Clients));
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        using var host = new HistoryGlobalTestHost(repo.Context, context, new PlatformUiDispatcher(), refs);

        await host.LoadAsync();

        Assert.NotEmpty(refs.Threads);
        Assert.DoesNotContain(uiThread, refs.Threads);
    });

    [Fact]
    public void The_legend_is_rebuilt_at_once_when_empty_or_idle_and_a_few_times_a_second_while_loading()
    {
        TimeSpan soon = TimeSpan.FromMilliseconds(10);
        TimeSpan later = TimeSpan.FromSeconds(1);

        Assert.True(HistoryGlobalViewModel.IsLegendDue(true, 0, soon));
        Assert.True(HistoryGlobalViewModel.IsLegendDue(false, 4, soon));
        Assert.False(HistoryGlobalViewModel.IsLegendDue(true, 4, soon));
        Assert.True(HistoryGlobalViewModel.IsLegendDue(true, 4, later));
    }

    private sealed class ThreadRecordingRefService : IRepoRefService
    {
        private readonly IRepoRefService inner;
        private readonly List<int> threads = [];

        public ThreadRecordingRefService(IRepoRefService inner)
        {
            this.inner = inner;
        }

        public IReadOnlyList<int> Threads
        {
            get
            {
                lock (threads)
                {
                    return [.. threads];
                }
            }
        }

        public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            lock (threads)
            {
                threads.Add(Environment.CurrentManagedThreadId);
            }

            return inner.GetRefsAsync(repo, cancellationToken);
        }
    }

    private static List<HistoryGlobalPillKind> BisectPillKinds(HistoryGlobalTestHost host)
    {
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = host.Model.Layout!.GetBounds();
        host.Model.Layout.QueryDetailed(bounds.Left - 100, bounds.Right + 100, true, list);
        return list.Labels.ToArray().SelectMany(label => label.Pills).Where(pill => pill.IsBisect).Select(pill => pill.Kind).ToList();
    }

    private static GitObjectId AddOtherBranch(TempRepo repo)
    {
        repo.Git("checkout", "-q", "-b", "other", "main");
        GitObjectId other = repo.CommitFile("o.txt", "1", "other only");
        repo.Git("checkout", "-q", "feature");
        return other;
    }

    private static GitObjectId LostId(HistoryGlobalTestHost host)
    {
        HistoryGlobalLayout layout = host.Model.Layout!;
        int lostRow = Enumerable.Range(0, layout.RowCount).First(row => layout.Describe(row)!.Class == HistoryGlobalNodeClass.Lost);
        return layout.IdOf(lostRow);
    }

    private static TempRepo BuildRepo(out GitObjectId head, out GitObjectId root)
    {
        TempRepo repo = TempRepo.Init();
        root = repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "main two");
        repo.Git("checkout", "-q", "-b", "feature");
        repo.CommitFile("b.txt", "1", "feature one");
        head = repo.CommitFile("b.txt", "2", "feature two");
        repo.Git("checkout", "-q", "-b", "scratch", "main");
        repo.CommitFile("c.txt", "1", "scratch only");
        repo.Git("checkout", "-q", "feature");
        repo.Git("branch", "-D", "scratch");
        repo.Write("b.txt", "stashed");
        repo.Git("stash", "push", "-m", "wip stash");
        return repo;
    }
}
