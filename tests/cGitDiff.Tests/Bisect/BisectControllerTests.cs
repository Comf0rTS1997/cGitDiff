using cGitDiff.AppModes;
using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectControllerTests : IDisposable
{
    private readonly BisectControllerHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Starting_between_two_commits_asks_first_and_then_puts_the_window_in_bisect_mode()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.Next = Testing();

        await host.Controller.StartBetweenAsync(Bad, Good);

        var dialog = Assert.Single(host.Dialogs.Customs);
        Assert.Equal("Start bisect?", dialog.Title);
        Assert.IsType<BisectStartDialogViewModel>(dialog.Content);
        Assert.Equal([$"plan-between {Bad} {Good}", $"start {Good} {Bad}"], host.Service.Calls);
        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
        Assert.True(host.Session.IsActive);
        Assert.Equal(Test, host.Session.TestCommit);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.StartsWith("Bisect mode", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Starting_selects_the_commit_under_test_in_history()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.Next = Testing();

        await host.Controller.StartFromAsync(Good, Bad);

        var visit = Assert.Single(host.Navigator.Visits);
        Assert.Equal(WorkspacePageKeys.History, visit.Key);
        Assert.Equal(new HistoryPageRequest(Test, null), visit.Parameter);
    }

    [Fact]
    public async Task A_start_the_user_cancels_in_the_dialog_changes_nothing()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.Next = Testing();
        host.Dialogs.CustomResult = false;

        await host.Controller.StartFromAsync(Good, Bad);

        Assert.Equal(["plan " + Good + " " + Bad], host.Service.Calls);
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
        Assert.False(host.Session.IsActive);
    }

    [Fact]
    public async Task A_pair_that_cannot_be_bisected_gets_a_plain_error_and_no_dialog()
    {
        host.Service.PlanFailure = new GitError([], 1, "x", "These two commits are not on one line of history; pick a commit and one of its ancestors.");

        await host.Controller.StartBetweenAsync(Bad, Good);

        var error = Assert.Single(host.Dialogs.Errors);
        Assert.Equal("Cannot bisect", error.Title);
        Assert.Contains("not on one line of history", error.Message);
        Assert.Empty(host.Dialogs.Customs);
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
    }

    [Fact]
    public async Task A_start_that_git_fails_shows_the_error_and_leaves_the_window_normal()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.StepFailure = new GitError(["bisect", "start"], 128, "fatal: nope");

        await host.Controller.StartFromAsync(Good, Bad);

        Assert.Single(host.Dialogs.Errors);
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
    }

    [Fact]
    public async Task Marking_good_applies_the_next_state_selects_its_commit_and_says_so()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = Testing() with { Test = Middle, Left = 0, Right = 0 };

        await host.Controller.MarkAsync(BisectVerdict.Good, null);

        Assert.Equal(["mark Good -"], host.Service.Calls);
        Assert.Equal(Middle, host.Session.TestCommit);
        Assert.Equal(new HistoryPageRequest(Middle, null), Assert.Single(host.Navigator.Visits).Parameter);
        Assert.Equal((ToastKind.Info, "Marked good — now testing 4000000"), Assert.Single(host.Toasts.Toasts));
    }

    [Fact]
    public async Task Marking_the_commit_under_test_by_id_marks_the_checked_out_commit()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = Testing();

        await host.Controller.MarkAsync(BisectVerdict.Bad, Test);
        await host.Controller.MarkAsync(BisectVerdict.Skip, Middle);

        Assert.Equal(["mark Bad -", $"mark Skip {Middle}"], host.Service.Calls);
    }

    [Fact]
    public async Task Marking_the_last_commit_reports_the_first_bad_one_and_stays_in_bisect_mode()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = Found();

        await host.Controller.BadCommand.ExecuteAsync(null);

        Assert.Equal(BisectPhase.FirstBadFound, host.Session.State!.Phase);
        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
        Assert.Equal((ToastKind.Success, "Found it: 5000000 is the first bad commit"), Assert.Single(host.Toasts.Toasts));
        Assert.False(host.Controller.CanMark);
        Assert.Equal(new HistoryPageRequest(Bad, null), Assert.Single(host.Navigator.Visits).Parameter);
    }

    [Fact]
    public async Task Marking_until_only_skipped_commits_are_left_warns()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = SkippedOnly();

        await host.Controller.SkipCommand.ExecuteAsync(null);

        Assert.Equal((ToastKind.Warning, "Only skipped commits are left — see the bar above"), Assert.Single(host.Toasts.Toasts));
        Assert.False(host.Controller.CanMark);
    }

    [Fact]
    public async Task A_mark_without_a_bisect_to_mark_does_nothing()
    {
        await host.Controller.MarkAsync(BisectVerdict.Good, null);
        await host.Controller.GoodCommand.ExecuteAsync(null);

        Assert.Empty(host.Service.Calls);
        Assert.False(host.Controller.GoodCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_mark_git_refuses_shows_the_error_and_keeps_the_state()
    {
        await host.StartedAsync(Testing());
        host.Service.StepFailure = new GitError(["bisect", "good"], 1, "was both good and bad");

        await host.Controller.MarkAsync(BisectVerdict.Good, null);

        Assert.Single(host.Dialogs.Errors);
        Assert.Equal(Test, host.Session.TestCommit);
        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
    }

    [Fact]
    public async Task Ending_puts_the_window_back_to_normal_and_says_which_branch_it_is_on()
    {
        await host.StartedAsync(Testing());

        await host.Controller.EndAsync();

        Assert.Equal(["end"], host.Service.Calls);
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
        Assert.False(host.Session.IsActive);
        Assert.Equal((ToastKind.Info, "Bisect ended — back on main"), Assert.Single(host.Toasts.Toasts));
        Assert.False(host.Controller.EndCommand.CanExecute(null));
    }

    [Fact]
    public async Task Ending_a_bisect_that_started_on_a_bare_commit_names_no_branch()
    {
        await host.StartedAsync(Testing());
        host.Service.EndResult = new BisectEndResult(null, BisectStashOutcome.NotUsed, null);

        await host.Controller.EndAsync();

        Assert.Equal("Bisect ended — back on the commit you started from", Assert.Single(host.Toasts.Toasts).Text);
    }

    [Fact]
    public async Task Ending_with_a_kept_stash_tells_the_user_where_the_changes_are()
    {
        await host.StartedAsync(Testing());
        host.Service.EndResult = new BisectEndResult("main", BisectStashOutcome.KeptConflict, "Putting your changes back hit conflicts; they are kept in the stash list.");

        await host.Controller.EndAsync();

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("kept in the stash list", StringComparison.Ordinal));
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
    }

    [Fact]
    public async Task An_end_that_fails_keeps_the_bisect_going()
    {
        await host.StartedAsync(Testing());
        host.Service.EndFailure = new GitError(["bisect", "reset"], 1, "error: Your local changes would be overwritten");

        await host.Controller.EndAsync();

        Assert.Single(host.Dialogs.Errors);
        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
        Assert.True(host.Session.IsActive);
    }

    [Fact]
    public void A_worktree_that_is_mid_bisect_when_it_is_focused_enters_bisect_mode_and_shows_the_commit()
    {
        host.Service.Current = Testing();

        host.Workspace.Focus(FakeWorkspace.MakeRepo("other-repo"));

        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
        Assert.Equal(Test, host.Session.TestCommit);
        Assert.Equal(new HistoryPageRequest(Test, null), Assert.Single(host.Navigator.Visits).Parameter);
    }

    [Fact]
    public void A_window_that_already_has_a_repository_reads_the_state_when_the_controller_is_made()
    {
        host.Service.Current = Testing();

        using var late = new BisectController(host.Service, new BisectSession(), host.Gate, host.Workspace, host.Runner, host.Dialogs, host.Toasts, host.Navigator, new cGitDiff.Tests.Shell.FakeLogService());

        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
    }

    [Fact]
    public void Closing_the_repository_or_moving_to_a_clean_one_leaves_bisect_mode()
    {
        host.Service.Current = Testing();
        host.Workspace.Focus(FakeWorkspace.MakeRepo("a"));
        host.Service.Current = null;

        host.Workspace.Focus(FakeWorkspace.MakeRepo("b"));

        Assert.Equal(AppMode.Normal, host.Gate.Mode);
        Assert.False(host.Session.IsActive);

        host.Service.Current = Testing();
        host.Workspace.Focus(FakeWorkspace.MakeRepo("c"));
        host.Workspace.Focus(null);

        Assert.Equal(AppMode.Normal, host.Gate.Mode);
    }

    [Fact]
    public void A_change_to_the_refs_reads_the_state_again_but_a_change_to_files_does_not()
    {
        int before = host.Service.Reads;

        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree | RepoChangeFlags.Index);
        Assert.Equal(before, host.Service.Reads);

        host.Service.Current = Testing();
        host.Workspace.RequestRefresh(RepoChangeFlags.State);

        Assert.Equal(before + 1, host.Service.Reads);
        Assert.Equal(AppMode.Bisect, host.Gate.Mode);
    }

    [Fact]
    public async Task The_refresh_the_runner_asks_for_after_an_action_does_not_read_the_state_a_second_time()
    {
        await host.StartedAsync(Testing());
        int before = host.Service.Reads;
        host.Service.Next = Testing() with { Test = Middle };

        await host.Controller.MarkAsync(BisectVerdict.Good, null);

        Assert.Equal(before, host.Service.Reads);
    }

    [Fact]
    public void A_state_that_cannot_be_read_shows_an_error_toast_and_changes_nothing()
    {
        var failing = new ReadFailingService(new GitError(["rev-list"], 128, "fatal: bad object"));

        using var late = new BisectController(failing, new BisectSession(), host.Gate, host.Workspace, host.Runner, host.Dialogs, host.Toasts, host.Navigator, new cGitDiff.Tests.Shell.FakeLogService());

        Assert.Equal(AppMode.Normal, host.Gate.Mode);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Error && toast.Text.Contains("bad object", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bisect_that_ended_outside_the_app_leaves_bisect_mode_and_puts_the_stashed_changes_back()
    {
        await host.StartedAsync(Testing());
        host.Service.Current = null;
        host.Service.RestoreResult = new BisectStashRestore(BisectStashOutcome.Restored, null);

        await host.Controller.RefreshAsync();

        Assert.Equal(AppMode.Normal, host.Gate.Mode);
        Assert.False(host.Session.IsActive);
        Assert.Equal(["restore-stash"], host.Service.Calls);
        Assert.Equal(
            [(ToastKind.Info, "The bisect was ended outside cGitDiff"), (ToastKind.Info, "Your stashed changes are back")],
            host.Toasts.Toasts);
    }

    [Fact]
    public async Task A_stash_that_cannot_be_put_back_after_an_outside_end_is_reported_as_kept()
    {
        await host.StartedAsync(Testing());
        host.Service.Current = null;
        host.Service.RestoreResult = new BisectStashRestore(BisectStashOutcome.KeptConflict, "Putting your changes back hit conflicts; they are kept in the stash list.");

        await host.Controller.RefreshAsync();

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("kept in the stash list", StringComparison.Ordinal));
        Assert.DoesNotContain(host.Toasts.Toasts, toast => toast.Text == "Your stashed changes are back");
    }

    [Fact]
    public async Task An_outside_end_with_no_stash_only_says_so()
    {
        await host.StartedAsync(Testing());
        host.Service.Current = null;

        await host.Controller.RefreshAsync();

        Assert.Equal([(ToastKind.Info, "The bisect was ended outside cGitDiff")], host.Toasts.Toasts);
    }

    [Fact]
    public async Task Ending_inside_the_app_does_not_put_the_stash_back_a_second_time()
    {
        await host.StartedAsync(Testing());
        await host.Controller.EndAsync();
        host.Service.Current = null;

        await host.Controller.RefreshAsync();

        Assert.Equal(["end"], host.Service.Calls);
    }

    [Fact]
    public async Task Moving_the_window_to_another_repository_does_not_touch_the_stash_of_the_one_it_left()
    {
        await host.StartedAsync(Testing());
        host.Service.Current = null;

        host.Workspace.Focus(FakeWorkspace.MakeRepo("other-repo"));
        host.Workspace.Focus(null);

        Assert.DoesNotContain("restore-stash", host.Service.Calls);
        Assert.Equal(AppMode.Normal, host.Gate.Mode);
    }

    [Fact]
    public async Task The_commands_follow_the_state()
    {
        Assert.True(host.Controller.StartCommand.CanExecute(null));
        Assert.False(host.Controller.EndCommand.CanExecute(null));

        await host.StartedAsync(Testing());

        Assert.False(host.Controller.StartCommand.CanExecute(null));
        Assert.True(host.Controller.GoodCommand.CanExecute(null));
        Assert.True(host.Controller.BadCommand.CanExecute(null));
        Assert.True(host.Controller.SkipCommand.CanExecute(null));
        Assert.True(host.Controller.EndCommand.CanExecute(null));
    }

    [Fact]
    public async Task Starting_from_the_palette_without_a_selection_and_without_text_does_nothing()
    {
        await host.Controller.StartCommand.ExecuteAsync(null);

        Assert.Empty(host.Service.Calls);
        Assert.Empty(host.Dialogs.Customs);
    }

    private sealed class ReadFailingService(Exception failure) : IBisectService
    {
        public Task<BisectState?> ReadAsync(RepoContext repo, CancellationToken cancellationToken) => Task.FromException<BisectState?>(failure);

        public Task<BisectPlan> PlanBetweenAsync(RepoContext repo, GitObjectId first, GitObjectId second, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BisectPlan> PlanAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BisectState> StartAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BisectState> MarkAsync(RepoContext repo, BisectVerdict verdict, GitObjectId? rev, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BisectEndResult> EndAsync(RepoContext repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BisectStashRestore> RestoreStashAsync(RepoContext repo, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
