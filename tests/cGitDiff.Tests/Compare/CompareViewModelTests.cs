using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Tests.Blame;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Compare;

/// <summary>The Compare window view model over real git in a temp repository.</summary>
public sealed class CompareViewModelTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public CompareViewModelTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    // main: base - onMain; feature: base - featureOne - featureTwo
    private (GitObjectId OnMain, GitObjectId FeatureOne, GitObjectId FeatureTwo) Diverge()
    {
        repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");
        GitObjectId featureOne = repo.CommitFile("feature.txt", "f1\n", "feature one");
        GitObjectId featureTwo = repo.CommitFile("feature.txt", "f1\nf2\n", "feature two");
        repo.Checkout("main");
        GitObjectId onMain = repo.CommitFile("main.txt", "m\n", "on main");
        return (onMain, featureOne, featureTwo);
    }

    private async Task<CompareViewModel> OpenAsync(CompareSpec spec)
    {
        await host.FocusAsync();
        CompareViewModel window = host.CreateCompare();
        await window.StartAsync(host.Context, spec);
        await window.LastDiffLoad;
        await BlameAppHost.SettleAsync(window.Diff);
        return window;
    }

    [Fact]
    public async Task Opening_a_pair_fills_the_headers_the_two_commit_lists_and_the_file_list()
    {
        var (onMain, featureOne, featureTwo) = Diverge();

        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        Assert.Equal("main...feature — Compare — " + host.Context.DisplayName, window.Title);
        Assert.Equal(["Only in main (1)", "Only in feature (2)"], [window.LeftHeader, window.RightHeader]);
        Assert.Equal([onMain], window.LeftCommits.Select(row => row.Id));
        Assert.Equal([featureTwo, featureOne], window.RightCommits.Select(row => row.Id));
        Assert.Equal(["feature.txt"], window.Files.Select(file => file.Path));
        Assert.Equal("Files changed (1)", window.FilesHeader);
        Assert.StartsWith("merge base ", window.MergeBaseText);
        Assert.False(window.IsLoading);
        Assert.Null(window.Error);
    }

    [Fact]
    public async Task A_file_of_the_list_gets_the_contributed_menu_with_the_second_commit_as_source()
    {
        var (_, _, featureTwo) = Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        var items = window.BuildFileMenu(window.Files[0]);

        Assert.Equal(["Contributed"], items.Select(item => item.Header));
        cGitDiff.Menus.MenuFileContext context = Assert.Single(host.FileContributor.Contexts);
        Assert.Equal(["feature.txt"], context.Paths);
        Assert.Equal(cGitDiff.Menus.MenuFileSource.Commit(featureTwo), context.Source);
    }

    [Fact]
    public async Task A_file_compared_with_the_working_tree_gets_the_working_tree_as_source()
    {
        Diverge();
        repo.Write("main.txt", "changed" + Environment.NewLine);
        CompareViewModel window = await OpenAsync(new CompareSpec("main", null, false));

        window.BuildFileMenu(window.Files[0]);

        Assert.Equal(cGitDiff.Menus.MenuFileSource.WorkingTree, Assert.Single(host.FileContributor.Contexts).Source);
    }

    [Fact]
    public async Task The_first_file_is_picked_and_its_diff_of_the_range_is_shown_read_only()
    {
        Diverge();

        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        await BlameWait.UntilAsync(() => window.Diff.Source is not null);

        Assert.Same(window.Files[0], window.SelectedFile);
        Assert.True(window.Diff.IsReadOnly);
        var target = Assert.IsType<DiffTarget.CommitRange>(window.Diff.Location!.Target);
        Assert.True(target.ThreeDot);
    }

    [Fact]
    public async Task Switching_to_two_dots_lists_the_files_tree_to_tree_and_changes_the_title_but_not_the_commit_lists()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        await window.SetTwoDotCommand.ExecuteAsync(null);

        Assert.Equal(["feature.txt", "main.txt"], window.Files.Select(file => file.Path));
        Assert.Equal("main..feature — Compare — " + host.Context.DisplayName, window.Title);
        Assert.True(window.IsTwoDot);
        Assert.Single(window.LeftCommits);
        Assert.Equal(2, window.RightCommits.Count);
    }

    private async Task ShowCommitAsync(CompareViewModel window, CompareCommitRow row)
    {
        window.SelectedRow = row;
        await window.LastCommitLoad;
        await BlameWait.UntilAsync(() => window.Commit.Diff.Source is not null && !window.Commit.Diff.IsLoading);
    }

    [Fact]
    public async Task Clicking_a_commit_shows_its_files_and_diff_in_the_window_and_asks_no_other_window_for_anything()
    {
        var (onMain, _, featureTwo) = Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        await ShowCommitAsync(window, window.RightCommits[0]);

        Assert.True(window.IsShowingCommit);
        Assert.Equal(featureTwo, window.Commit.CommitId);
        Assert.Equal(["feature.txt"], window.Commit.Files.Select(file => file.Path));
        Assert.Equal(featureTwo, Assert.IsType<DiffTarget.CommitVsFirstParent>(window.Commit.Diff.Location!.Target).Id);
        Assert.Equal("Commit " + featureTwo.ToShortString(7) + " · feature two", window.CommitHeaderText);
        Assert.Empty(host.Navigator.Navigations);

        await ShowCommitAsync(window, window.LeftCommits[0]);

        Assert.Equal(onMain, window.Commit.CommitId);
        Assert.Equal(["main.txt"], window.Commit.Files.Select(file => file.Path));
        Assert.Empty(host.Navigator.Navigations);
    }

    [Fact]
    public async Task Picking_a_file_row_after_a_commit_goes_back_to_the_comparison_even_for_the_file_that_was_picked_before()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        CompareFileRow file = window.Files[0];
        await ShowCommitAsync(window, window.RightCommits[0]);

        window.SelectedRow = file;

        Assert.False(window.IsShowingCommit);
        Assert.Same(file, window.SelectedFile);
        Assert.IsType<DiffTarget.CommitRange>(window.Diff.Location!.Target);
    }

    [Fact]
    public async Task The_way_back_shows_the_comparison_again_with_its_file_picked()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        CompareFileRow file = window.Files[0];
        await ShowCommitAsync(window, window.LeftCommits[0]);

        window.BackToComparisonCommand.Execute(null);

        Assert.False(window.IsShowingCommit);
        Assert.Same(file, window.SelectedRow);
        Assert.Same(file, window.SelectedFile);
    }

    [Fact]
    public async Task A_parent_link_in_the_commit_pane_stays_in_the_window_and_the_header_follows_it()
    {
        var (_, featureOne, featureTwo) = Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        await ShowCommitAsync(window, window.RightCommits[0]);

        await window.Commit.ShowParentCommand.ExecuteAsync(window.Commit.Parents.Single());

        Assert.Equal(featureOne, window.Commit.CommitId);
        Assert.StartsWith("Commit " + featureOne.ToShortString(7), window.CommitHeaderText, StringComparison.Ordinal);
        Assert.NotEqual(featureTwo, window.Commit.CommitId);
        Assert.Empty(host.Navigator.Navigations);
    }

    [Fact]
    public async Task Comparing_other_refs_leaves_the_commit_and_shows_the_new_comparison()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        await ShowCommitAsync(window, window.RightCommits[0]);

        window.ToText = "main";
        await window.ApplyRefsCommand.ExecuteAsync(null);

        Assert.False(window.IsShowingCommit);
        Assert.True(window.Commit.CommitId.IsEmpty);
    }

    [Fact]
    public async Task The_commit_pane_offers_no_pop_out_and_no_close_and_leaves_its_title_to_the_window_header()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        Assert.False(window.Commit.CanOpenInWindow);
        Assert.False(window.Commit.CanClose);
        Assert.False(window.Commit.HasTitleBand);
    }

    [Fact]
    public async Task A_ref_that_does_not_resolve_is_named_in_the_window_instead_of_closing_it()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        window.ToText = "nope";
        await window.ApplyRefsCommand.ExecuteAsync(null);

        Assert.Contains("nope", window.Error);
        Assert.Empty(window.Files);
        Assert.False(window.IsLoading);
    }

    [Fact]
    public async Task An_empty_ref_asks_for_two_refs_without_running_git()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        window.FromText = "  ";
        await window.ApplyRefsCommand.ExecuteAsync(null);

        Assert.Contains("Pick two", window.Error);
    }

    [Fact]
    public async Task Opening_with_only_the_first_side_offers_the_refs_and_asks_for_the_second_without_running_git()
    {
        Diverge();
        await host.FocusAsync();
        var service = new CountingCompareService(host.Kit.Compare);
        CompareViewModel window = host.CreateCompare(service, host.CreateDiff());

        await window.StartAsync(host.Context, new CompareSpec("feature", string.Empty, true));

        Assert.Equal(0, service.Calls);
        Assert.True(window.NeedsSecondRef);
        Assert.Equal(("feature", string.Empty), (window.FromText, window.ToText));
        Assert.Contains("main", window.RefChoices);
        Assert.Contains("Pick two", window.Error);
        Assert.Equal((true, false), (window.IsThreeDot, window.IsWorkingTree));
        Assert.True(window.SwapCommand.CanExecute(null));
        Assert.False(window.IsLoading);
        Assert.False(window.HasNoDifferences);
        Assert.Equal("feature — Compare — " + host.Context.DisplayName, window.Title);
    }

    [Fact]
    public async Task Toggling_the_dots_while_the_second_side_is_missing_keeps_asking_for_it()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("feature", string.Empty, true));

        await window.SetTwoDotCommand.ExecuteAsync(null);

        Assert.True(window.IsTwoDot);
        Assert.Contains("Pick two", window.Error);
        Assert.Equal("feature — Compare — " + host.Context.DisplayName, window.Title);
    }

    [Fact]
    public async Task Picking_the_second_side_compares_the_pair_and_reports_it_to_whoever_keys_the_window()
    {
        var (_, featureOne, featureTwo) = Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", string.Empty, true));
        CompareSpec? changed = null;
        window.SpecChanged += (_, spec) => changed = spec;

        window.ToText = "feature";
        await window.ApplyRefsCommand.ExecuteAsync(null);

        Assert.Equal(new CompareSpec("main", "feature", true), changed);
        Assert.False(window.NeedsSecondRef);
        Assert.Null(window.Error);
        Assert.Equal([featureTwo, featureOne], window.RightCommits.Select(row => row.Id));
        Assert.Equal(["feature.txt"], window.Files.Select(file => file.Path));
        Assert.Equal("main...feature — Compare — " + host.Context.DisplayName, window.Title);
    }

    [Fact]
    public async Task Editing_the_refs_compares_the_new_pair_in_the_same_window()
    {
        Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        window.ToText = "main";
        await window.ApplyRefsCommand.ExecuteAsync(null);

        Assert.Empty(window.Files);
        Assert.Empty(window.RightCommits);
        Assert.True(window.HasNoDifferences);
        Assert.Equal("main...main — Compare — " + host.Context.DisplayName, window.Title);
    }

    [Fact]
    public async Task Swapping_exchanges_the_two_sides_and_compares_again()
    {
        var (onMain, featureOne, featureTwo) = Diverge();
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        await window.SwapCommand.ExecuteAsync(null);

        Assert.Equal(("feature", "main"), (window.FromText, window.ToText));
        Assert.Equal([featureTwo, featureOne], window.LeftCommits.Select(row => row.Id));
        Assert.Equal([onMain], window.RightCommits.Select(row => row.Id));
    }

    [Fact]
    public async Task A_commit_against_the_disk_has_no_commit_lists_and_lists_untracked_files_as_all_added()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("keep.txt", "k\nchanged\n");
        repo.Write("fresh.txt", "new\n");

        CompareViewModel window = await OpenAsync(new CompareSpec("HEAD", null, false));
        await BlameWait.UntilAsync(() => window.Diff.Source is not null);

        Assert.True(window.IsWorkingTree);
        Assert.Empty(window.LeftCommits);
        Assert.Empty(window.RightCommits);
        Assert.Equal(["fresh.txt", "keep.txt"], window.Files.Select(file => file.Path));
        Assert.Equal([true, false], window.Files.Select(file => file.IsUntracked));
        Assert.Equal("HEAD ↔ uncommitted files — Compare — " + host.Context.DisplayName, window.Title);
        Assert.False(window.SwapCommand.CanExecute(null));
    }

    [Fact]
    public async Task Picking_an_untracked_file_shows_it_as_all_added()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("fresh.txt", "new\n");
        CompareViewModel window = await OpenAsync(new CompareSpec("HEAD", null, false));
        await BlameWait.UntilAsync(() => window.Diff.Source is not null);

        Assert.IsType<DiffTarget.WorkingTreeVsIndex>(window.Diff.Location!.Target);
        Assert.Equal(DiffFileChangeStatus.Added, window.Diff.Source!.Status);
    }

    [Fact]
    public async Task The_ref_boxes_offer_head_branches_and_tags()
    {
        Diverge();
        repo.Tag("v1");

        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        Assert.Equal("HEAD", window.RefChoices[0]);
        Assert.Contains("feature", window.RefChoices);
        Assert.Contains("v1", window.RefChoices);
    }

    [Fact]
    public async Task The_error_of_a_three_dot_comparison_goes_away_when_two_dots_are_chosen()
    {
        repo.CommitFile("a.txt", "one", "root a");
        repo.Git("checkout", "--orphan", "other");
        repo.Git("rm", "-rf", ".");
        repo.CommitFile("b.txt", "two", "root b");

        CompareViewModel window = await OpenAsync(new CompareSpec("main", "other", true));
        Assert.NotNull(window.Error);
        Assert.Empty(window.Files);

        await window.SetTwoDotCommand.ExecuteAsync(null);
        await window.LastDiffLoad;

        Assert.Null(window.Error);
        Assert.Equal(["a.txt", "b.txt"], window.Files.Select(file => file.Path));
        Assert.Equal("Files changed (2)", window.FilesHeader);
    }

    [Fact]
    public async Task A_failing_file_list_after_switching_dots_empties_the_list_instead_of_keeping_the_other_dots_files()
    {
        repo.CommitFile("a.txt", "one", "root a");
        repo.Git("checkout", "--orphan", "other");
        repo.Git("rm", "-rf", ".");
        repo.CommitFile("b.txt", "two", "root b");
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "other", false));
        Assert.NotEmpty(window.Files);

        await window.SetThreeDotCommand.ExecuteAsync(null);

        Assert.NotNull(window.Error);
        Assert.Empty(window.Files);
    }

    [Fact]
    public async Task A_commit_batch_that_arrives_after_a_newer_comparison_started_is_dropped()
    {
        await host.FocusAsync();
        var service = new GatedCompareService();
        CompareViewModel window = host.CreateCompare(service, new DiffViewModel());
        Task first = window.StartAsync(host.Context, new CompareSpec("main", "other", true));
        await service.FirstLeftStarted.Task;

        window.ToText = "again";
        await window.ApplyRefsCommand.ExecuteAsync(null);
        service.FirstLeftGate.SetResult();
        await first;

        Assert.Equal([GatedCompareService.FreshId], window.LeftCommits.Select(row => row.Id));
    }

    [Fact]
    public async Task A_file_the_diff_cannot_read_is_reported_by_the_diff_view_instead_of_escaping_the_load_the_window_starts_by_itself()
    {
        repo.CommitFile("a.txt", "one", "base");
        repo.Write("a.txt", "two");
        await host.FocusAsync();
        CompareViewModel window = host.CreateCompare(host.Kit.Compare, host.CreateDiff(new UnreadableDiffService()));

        await window.StartAsync(host.Context, new CompareSpec("HEAD", null, false));
        await window.LastDiffLoad;

        Assert.Contains("denied", window.Diff.ErrorMessage);
        Assert.Null(window.Diff.Source);
    }

    /// <summary>Counts every question the window asks git about the comparison and passes it on.</summary>
    private sealed class CountingCompareService : ICompareService
    {
        private readonly ICompareService inner;

        public CountingCompareService(ICompareService inner)
        {
            this.inner = inner;
        }

        public int Calls { get; private set; }

        public Task<CompareSummary> GetSummaryAsync(RepoContext repo, CompareSpec spec, CancellationToken cancellationToken)
        {
            Calls++;
            return inner.GetSummaryAsync(repo, spec, cancellationToken);
        }

        public IAsyncEnumerable<HistoryCommitBatch> StreamSideAsync(RepoContext repo, CompareSummary summary, CompareSide side, CancellationToken cancellationToken)
        {
            Calls++;
            return inner.StreamSideAsync(repo, summary, side, cancellationToken);
        }

        public Task<IReadOnlyList<CompareFile>> GetFilesAsync(RepoContext repo, CompareSummary summary, bool threeDot, CancellationToken cancellationToken)
        {
            Calls++;
            return inner.GetFilesAsync(repo, summary, threeDot, cancellationToken);
        }
    }
}
