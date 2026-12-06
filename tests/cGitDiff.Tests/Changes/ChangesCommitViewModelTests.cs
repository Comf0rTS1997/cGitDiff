using cGitDiff.Changes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesCommitViewModelTests : IDisposable
{
    private readonly ChangesTestHost host = new();
    private readonly ChangesCommitViewModel commit;

    public ChangesCommitViewModelTests()
    {
        commit = host.CreateCommit();
        Apply("feature/x", staged: 1, unstaged: 0, conflicts: 0);
    }

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void Stays_enabled_with_no_summary_and_nothing_staged()
    {
        Assert.True(commit.CanCommit);
        Assert.Null(commit.DisabledReason);

        Apply("feature/x", staged: 0, unstaged: 2, conflicts: 0);

        Assert.True(commit.CanCommit);
        Assert.True(commit.CommitCommand.CanExecute(null));
        Assert.StartsWith("Commit", commit.ToolTipText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pressing_commit_with_no_summary_focuses_the_summary_box_and_shows_the_required_hint()
    {
        int focusRequests = 0;
        commit.SummaryFocusRequested += (_, _) => focusRequests++;

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Equal(1, focusRequests);
        Assert.True(commit.ShowsSummaryRequired);
        Assert.Equal("A summary is required to commit.", commit.SummaryRequiredHint);
        Assert.Empty(host.Commits.Requests);

        commit.Summary = "Now there is one";

        Assert.False(commit.ShowsSummaryRequired);
    }

    [Fact]
    public async Task Pressing_commit_with_a_blank_summary_counts_as_no_summary()
    {
        commit.Summary = "   ";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.True(commit.ShowsSummaryRequired);
        Assert.Empty(host.Commits.Requests);
    }

    [Fact]
    public async Task Pressing_commit_with_nothing_staged_says_so_and_commits_nothing()
    {
        commit.Summary = "Add a thing";
        Apply("feature/x", staged: 0, unstaged: 2, conflicts: 0);

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text == "Stage changes to commit them.");
        Assert.False(commit.ShowsSummaryRequired);
        Assert.Empty(host.Commits.Requests);
    }

    [Fact]
    public async Task A_local_commit_offers_undo_in_its_toast_and_a_pushed_one_does_not()
    {
        commit.Summary = "Local one";

        await commit.CommitCommand.ExecuteAsync(null);

        (ToastKind kind, string text, ToastAction action) = Assert.Single(host.Toasts.ActionToasts);
        Assert.Equal(ToastKind.Success, kind);
        Assert.StartsWith("Committed ", text, StringComparison.Ordinal);
        Assert.Equal("Undo", action.Label);

        host.Toasts.ActionToasts.Clear();
        host.Toasts.Toasts.Clear();
        Apply("feature/x", staged: 1, unstaged: 0, conflicts: 0);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Pushed one";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Empty(host.Toasts.ActionToasts);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Committed ", StringComparison.Ordinal));
    }

    [Fact]
    public void Is_disabled_while_conflicts_are_open()
    {
        commit.Summary = "Merge it";
        Apply("main", staged: 1, unstaged: 0, conflicts: 1);

        Assert.False(commit.CanCommit);
        Assert.Equal("Resolve the conflicts before committing.", commit.DisabledReason);
        Assert.False(commit.CommitCommand.CanExecute(null));
    }

    [Fact]
    public void Counts_the_summary_and_colours_it_at_fifty_and_seventy_two()
    {
        commit.Summary = new string('a', ChangesCommitViewModel.SoftSummaryLimit);
        Assert.Equal("50/72", commit.SummaryCounter);
        Assert.Equal(ChangesSummaryLevel.Fine, commit.SummaryLevel);

        commit.Summary = new string('a', ChangesCommitViewModel.SoftSummaryLimit + 1);
        Assert.Equal(ChangesSummaryLevel.Long, commit.SummaryLevel);

        commit.Summary = new string('a', ChangesCommitViewModel.HardSummaryLimit);
        Assert.Equal(ChangesSummaryLevel.Long, commit.SummaryLevel);

        commit.Summary = new string('a', ChangesCommitViewModel.HardSummaryLimit + 1);
        Assert.Equal(ChangesSummaryLevel.Over, commit.SummaryLevel);
    }

    [Fact]
    public void The_button_label_follows_the_mode_the_branch_and_amend()
    {
        Assert.Equal("Commit to feature/x", commit.ButtonText);

        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        Assert.Equal("Commit and push to feature/x", commit.ButtonText);
        Assert.Equal(Wpf.Ui.Controls.SymbolRegular.ArrowUpload24, commit.ButtonIcon);

        Assert.Equal("Amend and push", ChangesCommitViewModel.ButtonTextFor(ChangesCommitMode.CommitAndPush, true, "main"));
        Assert.Equal("Amend last commit", ChangesCommitViewModel.ButtonTextFor(ChangesCommitMode.Commit, true, "main"));
        Assert.Equal("Commit to detached HEAD", ChangesCommitViewModel.ButtonTextFor(ChangesCommitMode.Commit, false, null));
    }

    [Fact]
    public void Picking_a_mode_saves_it_and_does_not_commit()
    {
        commit.Summary = "Ready";

        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);

        Assert.Equal(ChangesCommitMode.CommitAndPush, host.State.CommitMode);
        Assert.Empty(host.Commits.Requests);
        Assert.Empty(host.Sync.Pushes);
        Assert.Equal(ChangesCommitMode.CommitAndPush, host.CreateCommit().Mode);
    }

    [Fact]
    public void The_menu_has_radio_items_for_the_modes_then_amend_and_stash_all()
    {
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);

        IReadOnlyList<MenuItemModel> menu = commit.BuildMenu();

        MenuItemModel[] radios = [.. menu.Where(item => item.RadioGroup is not null)];
        Assert.Equal(["Commit", "Commit and push"], radios.Select(item => item.Header).ToArray());
        Assert.Equal([false, true], radios.Select(item => item.IsChecked).ToArray());
        Assert.Contains(menu, item => item.Header == "Amend last commit");
        Assert.Contains(menu, item => item.Header == "Stash all");
    }

    [Fact]
    public void Stash_all_in_the_menu_is_disabled_when_nothing_changed()
    {
        Apply("main", staged: 0, unstaged: 0, conflicts: 0);

        MenuItemModel stash = commit.BuildMenu().Single(item => item.Header == "Stash all");

        Assert.False(stash.IsEnabled);
        Assert.NotNull(stash.DisabledReason);
    }

    [Fact]
    public async Task Commits_the_composed_message_with_the_options_and_clears_the_box()
    {
        commit.Summary = "Fix runner";
        commit.Description = "Quote the arguments.";
        commit.SignOff = true;
        commit.NoVerify = true;

        await commit.CommitCommand.ExecuteAsync(null);

        CommitRequestSnapshot request = Last();
        Assert.Equal("Fix runner\n\nQuote the arguments.", request.Message);
        Assert.True(request.SignOff);
        Assert.True(request.NoVerify);
        Assert.False(request.Amend);
        Assert.Equal(string.Empty, commit.Summary);
        Assert.Equal(string.Empty, commit.Description);
        Assert.Contains(host.Toasts.ActionToasts, toast => toast.Kind == ToastKind.Success && toast.Text.Contains("Fix runner", StringComparison.Ordinal));
        Assert.Contains(RepoChangeFlags.All, host.Workspace.Refreshes);
    }

    [Fact]
    public async Task Leaves_signing_to_git_and_sends_no_sign_flag()
    {
        commit.Summary = "Signed by git config, not by the app";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.DoesNotContain(typeof(cGitDiff.Core.Commit.CommitRequest).GetProperties(), property => property.Name == "Sign");
        Assert.Single(host.Commits.Requests);
    }

    [Fact]
    public async Task Asks_before_committing_to_a_protected_branch_and_stops_when_declined()
    {
        Apply("main", staged: 1, unstaged: 0, conflicts: 0);
        commit.Summary = "Straight to main";
        host.Dialogs.ConfirmResult = false;

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Single(host.Dialogs.Confirms);
        Assert.Contains("main is a protected branch", host.Dialogs.Confirms[0].Message, StringComparison.Ordinal);
        Assert.Empty(host.Commits.Requests);
        Assert.Equal("Straight to main", commit.Summary);
    }

    [Fact]
    public async Task Commits_to_a_protected_branch_after_the_user_agrees()
    {
        Apply("release-1.0", staged: 1, unstaged: 0, conflicts: 0);
        commit.Summary = "Hotfix";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Single(host.Dialogs.Confirms);
        Assert.Single(host.Commits.Requests);
        Assert.True(commit.IsProtectedBranch);
    }

    [Fact]
    public async Task Does_not_ask_on_an_ordinary_branch()
    {
        commit.Summary = "Quiet";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialogs.Confirms);
        Assert.False(commit.IsProtectedBranch);
    }

    [Fact]
    public async Task Keeps_the_message_and_shows_the_error_when_git_refuses_the_commit()
    {
        host.Commits.Failure = new GitError(["commit"], 1, "hook says no");
        commit.Summary = "Will fail";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Equal("Will fail", commit.Summary);
        Assert.Single(host.Dialogs.Errors);
        Assert.Empty(host.Sync.Pushes);
        Assert.False(commit.IsBusy);
    }

    [Fact]
    public async Task Amend_loads_the_last_message_and_giving_it_up_restores_the_draft()
    {
        host.Commits.LastMessage = "Old summary\n\nOld body.";
        commit.Summary = "My draft";
        commit.Description = "Draft body";

        await commit.ToggleAmendCommand.ExecuteAsync(null);

        Assert.True(commit.IsAmend);
        Assert.Equal("Old summary", commit.Summary);
        Assert.Equal("Old body.", commit.Description);
        Assert.Equal("Amend last commit", commit.ButtonText);

        await commit.ToggleAmendCommand.ExecuteAsync(null);

        Assert.False(commit.IsAmend);
        Assert.Equal("My draft", commit.Summary);
        Assert.Equal("Draft body", commit.Description);
    }

    [Fact]
    public async Task Amend_needs_no_staged_files_and_sends_the_amend_flag()
    {
        host.Commits.LastMessage = "Old summary";
        Apply("feature/x", staged: 0, unstaged: 1, conflicts: 0);

        await commit.ToggleAmendCommand.ExecuteAsync(null);
        Assert.True(commit.CanCommit);
        await commit.CommitCommand.ExecuteAsync(null);

        Assert.True(Last().Amend);
        Assert.False(commit.IsAmend);
    }

    [Fact]
    public async Task Amend_tells_the_user_when_the_last_message_cannot_be_read()
    {
        host.Commits.LastMessageFailure = new GitError(["log"], 128, "fatal: bad object HEAD");

        await commit.ToggleAmendCommand.ExecuteAsync(null);

        Assert.False(commit.IsAmend);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Error && toast.Text.Contains("bad object HEAD", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Amend_on_a_branch_without_commits_says_so()
    {
        host.Commits.LastMessage = null;

        await commit.ToggleAmendCommand.ExecuteAsync(null);

        Assert.False(commit.IsAmend);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("no commit to amend", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Commit_and_push_pushes_to_the_upstream_remote_without_setting_an_upstream()
    {
        host.Refs.Refs = Refs("feature/x", upstream: "fork/feature/x", remotes: ["origin/main", "fork/feature/x"]);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Ship it";

        await commit.CommitCommand.ExecuteAsync(null);

        cGitDiff.Core.Sync.SyncPushRequest push = Assert.Single(host.Sync.Pushes);
        Assert.Equal("fork", push.Remote);
        Assert.Equal("feature/x", push.Branch);
        Assert.False(push.SetUpstream);
        Assert.False(push.ForceWithLease);
    }

    [Fact]
    public async Task Commit_and_push_sets_the_upstream_when_there_is_none_and_prefers_origin()
    {
        host.Refs.Refs = Refs("feature/x", upstream: null, remotes: ["fork/main", "origin/main"]);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Ship it";

        await commit.CommitCommand.ExecuteAsync(null);

        cGitDiff.Core.Sync.SyncPushRequest push = Assert.Single(host.Sync.Pushes);
        Assert.Equal("origin", push.Remote);
        Assert.True(push.SetUpstream);
    }

    [Fact]
    public async Task Commit_and_push_with_no_remote_keeps_the_commit_and_warns()
    {
        host.Refs.Refs = Refs("feature/x", upstream: null, remotes: []);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Local only";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Single(host.Commits.Requests);
        Assert.Empty(host.Sync.Pushes);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("no remote", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Commit_and_push_goes_to_the_branch_the_upstream_names_when_it_differs_from_the_local_name()
    {
        host.Refs.Refs = Refs("feature/x", upstream: "origin/main", remotes: ["origin/main"]);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Fix on a differently named branch";

        await commit.CommitCommand.ExecuteAsync(null);

        cGitDiff.Core.Sync.SyncPushRequest push = Assert.Single(host.Sync.Pushes);
        Assert.Equal(("origin", "feature/x", "main"), (push.Remote, push.Branch, push.Destination));
    }

    [Fact]
    public async Task A_rejected_push_keeps_the_commit_and_explains_what_to_do()
    {
        host.Refs.Refs = Refs("feature/x", upstream: "origin/feature/x", remotes: ["origin/feature/x"]);
        host.Sync.PushFailure = new GitError(["push"], 1, " ! [rejected]        feature/x -> feature/x (non-fast-forward)");
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Rejected";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Single(host.Commits.Requests);
        Assert.Single(host.Dialogs.Errors);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("Fetch and integrate them, then push again", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_push_blocked_by_lfs_locks_names_the_lock_owners()
    {
        host.Refs.Refs = Refs("feature/x", upstream: "origin/feature/x", remotes: ["origin/feature/x"]);
        host.Sync.PushFailure = new GitError(["push"], 1, "Locking support detected on remote \"origin\".\nGit LFS: locked file(s) cannot be pushed\n* art/logo.psd - alice\n");
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Locked";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("art/logo.psd - alice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_push_that_fails_for_another_reason_shows_git_s_message()
    {
        host.Refs.Refs = Refs("feature/x", upstream: "origin/feature/x", remotes: ["origin/feature/x"]);
        host.Sync.PushFailure = new GitError(["push"], 128, "fatal: unable to access 'https://example/': Could not resolve host");
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Offline";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("The push failed: unable to access", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Commit_and_push_on_a_detached_head_commits_and_explains_why_it_did_not_push()
    {
        Apply(null, staged: 1, unstaged: 0, conflicts: 0);
        commit.SetModeCommand.Execute(ChangesCommitMode.CommitAndPush);
        commit.Summary = "Detached work";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.Single(host.Commits.Requests);
        Assert.Empty(host.Sync.Pushes);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("detached", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Keeps_a_draft_per_worktree_and_restores_it_on_the_next_visit()
    {
        commit.Summary = "Half written";
        commit.Description = "More to say";
        commit.SignOff = true;
        commit.SaveDraft();

        ChangesCommitViewModel next = host.CreateCommit();
        await next.InitializeAsync(CancellationToken.None);

        Assert.Equal("Half written", next.Summary);
        Assert.Equal("More to say", next.Description);
        Assert.True(next.SignOff);
    }

    [Fact]
    public async Task Fills_in_the_message_git_prepared_for_a_merge_when_the_box_is_empty()
    {
        host.Commits.PendingMessage = "Merge branch 'side'\n\nConflicts resolved.";

        await commit.InitializeAsync(CancellationToken.None);

        Assert.Equal("Merge branch 'side'", commit.Summary);
        Assert.Equal("Conflicts resolved.", commit.Description);
    }

    [Fact]
    public async Task Does_not_overwrite_a_saved_draft_with_the_merge_message()
    {
        commit.Summary = "My own words";
        commit.SaveDraft();
        host.Commits.PendingMessage = "Merge branch 'side'";

        ChangesCommitViewModel next = host.CreateCommit();
        await next.InitializeAsync(CancellationToken.None);

        Assert.Equal("My own words", next.Summary);
    }

    [Fact]
    public void Labels_the_message_as_a_merge_message_while_merging()
    {
        commit.ApplyStatus(new StatusBranchHeader("main", GitObjectId.Empty, null, 0, 0), new ChangesCounts(0, 1, 0, 0, 0), true);

        Assert.Equal("Merge commit message", commit.MessageLabel);
    }

    private CommitRequestSnapshot Last()
    {
        cGitDiff.Core.Commit.CommitRequest request = host.Commits.Requests.Last();
        return new CommitRequestSnapshot(request.Message, request.Amend, request.SignOff, request.NoVerify);
    }

    private void Apply(string? branch, int staged, int unstaged, int conflicts)
    {
        var header = new StatusBranchHeader(branch, GitObjectId.Empty, null, 0, 0);
        commit.ApplyStatus(header, new ChangesCounts(conflicts, staged, unstaged, unstaged, 0), false);
    }

    private static RepoRefs Refs(string branch, string? upstream, string[] remotes)
    {
        var local = new LocalBranchInfo(branch, GitObjectId.Empty, true, upstream, 0, 0, false, null, DateTimeOffset.UnixEpoch);
        RemoteBranchInfo[] remoteBranches = [.. remotes.Select(name => new RemoteBranchInfo(name, name[..name.IndexOf('/')], GitObjectId.Empty, DateTimeOffset.UnixEpoch))];
        return new RepoRefs([local], remoteBranches, [], new RepoHeadInfo(branch, GitObjectId.Empty), null);
    }

    private sealed record CommitRequestSnapshot(string Message, bool Amend, bool SignOff, bool NoVerify);
}
