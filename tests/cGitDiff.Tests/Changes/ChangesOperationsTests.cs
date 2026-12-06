using cGitDiff.Changes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Stash;
using cGitDiff.Diff;
using cGitDiff.Safety;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesOperationsTests : IDisposable
{
    private readonly ChangesTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Staging_files_calls_the_service_once_with_every_path_and_asks_for_a_refresh()
    {
        await host.Operations.StageAsync([ChangesEntries.Unstaged("a.txt"), ChangesEntries.Untracked("b.txt")]);

        Assert.Equal(["stage"], host.Staging.Calls);
        Assert.Equal(["a.txt", "b.txt"], host.Staging.Paths[0].ToArray());
        Assert.NotEmpty(host.Workspace.Refreshes);
    }

    [Fact]
    public async Task Unstaging_a_rename_includes_the_original_path()
    {
        await host.Operations.UnstageAsync([ChangesEntries.Renamed("new.txt", "old.txt")]);

        Assert.Equal(["new.txt", "old.txt"], host.Staging.Paths[0].ToArray());
    }

    [Fact]
    public async Task Discard_asks_with_the_file_list_and_does_nothing_when_declined()
    {
        host.Dialogs.DangerResult = false;

        await host.Operations.DiscardAsync([ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")]);

        Assert.Empty(host.Staging.Calls);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Equal(["a.txt", "b.txt"], host.Dialogs.Dangers[0].Items.ToArray());
        Assert.Contains("cannot be undone", host.Dialogs.Dangers[0].Consequence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Discard_runs_after_the_user_confirms()
    {
        await host.Operations.DiscardAsync([ChangesEntries.Unstaged("a.txt")]);

        Assert.Equal(["discard"], host.Staging.Calls);
        Assert.Equal(["a.txt"], host.Staging.Paths[0].ToArray());
    }

    [Fact]
    public async Task Discarding_only_untracked_files_says_they_are_deleted()
    {
        await host.Operations.DiscardAsync([ChangesEntries.Untracked("junk.txt")]);

        Assert.Equal("Delete untracked files?", host.Dialogs.Dangers[0].Title);
        Assert.Equal("Delete", host.Dialogs.Dangers[0].ConfirmText);
    }

    [Fact]
    public async Task Discard_skips_the_question_when_the_confirm_toggle_is_off()
    {
        host.Settings.Store.Update<SafetySettings>(current => current with { ConfirmDiscard = false });

        await host.Operations.DiscardAsync([ChangesEntries.Unstaged("a.txt")]);

        Assert.Empty(host.Dialogs.Dangers);
        Assert.Equal(["discard"], host.Staging.Calls);
    }

    [Fact]
    public async Task Discard_all_lists_only_tracked_unstaged_files()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("b.txt"));

        await host.Operations.DiscardAllUnstagedAsync();

        Assert.Equal(["a.txt", "b.txt"], host.Dialogs.Dangers[0].Items.ToArray());
        Assert.Equal(["discard-all"], host.Staging.Calls);
    }

    [Fact]
    public async Task Discard_all_with_nothing_to_discard_only_says_so()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"));

        await host.Operations.DiscardAllUnstagedAsync();

        Assert.Empty(host.Dialogs.Dangers);
        Assert.Empty(host.Staging.Calls);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("No tracked changes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Clean_shows_the_dry_run_list_and_removes_exactly_that_list()
    {
        host.Staging.Preview = ["junk/", "loose.txt"];

        await host.Operations.CleanUntrackedAsync();

        Assert.Equal(["junk/", "loose.txt"], host.Dialogs.Dangers[0].Items.ToArray());
        Assert.Equal(["preview-clean", "clean"], host.Staging.Calls);
        Assert.Equal(["junk/", "loose.txt"], host.Staging.Paths[0].ToArray());
    }

    [Fact]
    public async Task Clean_stops_when_declined_and_says_so_when_there_is_nothing_to_clean()
    {
        host.Staging.Preview = ["loose.txt"];
        host.Dialogs.DangerResult = false;
        await host.Operations.CleanUntrackedAsync();
        Assert.DoesNotContain("clean", host.Staging.Calls);

        host.Staging.Preview = [];
        await host.Operations.CleanUntrackedAsync();
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("No untracked files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Clean_caps_a_very_long_list_in_the_dialog()
    {
        host.Staging.Preview = [.. Enumerable.Range(0, 500).Select(i => $"junk/{i}.txt")];

        await host.Operations.CleanUntrackedAsync();

        Assert.Equal(201, host.Dialogs.Dangers[0].Items.Count);
        Assert.Contains("300 more", host.Dialogs.Dangers[0].Items[^1], StringComparison.Ordinal);
        Assert.Equal(500, host.Staging.Paths[0].Count);
    }

    [Fact]
    public async Task Stash_staged_refuses_files_that_also_have_unstaged_edits()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Both("mixed.txt"), ChangesEntries.Staged("clean.txt"));

        await host.Operations.StashStagedAsync();

        Assert.Empty(host.Stash.Pushes);
        ErrorMessage error = Assert.Single(host.Dialogs.Errors.Select(e => new ErrorMessage(e.Title, e.Message)));
        Assert.Contains("mixed.txt", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("clean.txt", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stash_staged_pushes_staged_only_when_no_file_is_mixed()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        await host.Operations.StashStagedAsync();

        StashPushRequest request = Assert.Single(host.Stash.Pushes);
        Assert.True(request.StagedOnly);
        Assert.False(request.KeepIndex);
        Assert.False(request.IncludeUntracked);
        Assert.Empty(request.Paths);
    }

    [Fact]
    public async Task Stash_unstaged_keeps_the_index_and_includes_untracked_files()
    {
        await host.Operations.StashUnstagedAsync();

        StashPushRequest request = Assert.Single(host.Stash.Pushes);
        Assert.True(request.KeepIndex);
        Assert.True(request.IncludeUntracked);
        Assert.False(request.StagedOnly);
    }

    [Fact]
    public async Task Stash_all_includes_untracked_files()
    {
        await host.Operations.StashAllAsync();

        StashPushRequest request = Assert.Single(host.Stash.Pushes);
        Assert.True(request.IncludeUntracked);
        Assert.False(request.KeepIndex);
        Assert.Empty(request.Paths);
    }

    [Fact]
    public async Task Stashing_selected_files_passes_their_paths_including_rename_origins()
    {
        await host.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt"), ChangesEntries.Renamed("new.txt", "old.txt")]);

        Assert.Equal(["a.txt", "new.txt", "old.txt"], host.Stash.Pushes[0].Paths.ToArray());
    }

    [Fact]
    public async Task Reports_when_there_was_nothing_to_stash()
    {
        host.Stash.PushResult = false;

        await host.Operations.StashAllAsync();

        Assert.Contains(host.Toasts.Toasts, toast => toast.Text == "Nothing to stash.");
    }

    [Fact]
    public async Task Ignoring_writes_to_the_chosen_file_and_confirms()
    {
        await host.Operations.IgnoreAsync("*.log", StagingIgnoreTarget.InfoExclude);

        Assert.Equal([$"ignore:{StagingIgnoreTarget.InfoExclude}:*.log"], host.Staging.Calls);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains(".git/info/exclude", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Applies_a_hunk_patch_to_the_side_the_request_names()
    {
        var request = new DiffStagingRequest(DiffStagingAction.Unstage, DiffStagingScope.Hunk, "a.txt", "PATCH", true, DiffStagingTarget.Index);

        await host.Operations.ApplyPatchAsync(request);

        (string patch, StagingPatchApplyTarget target, bool reverse) = Assert.Single(host.Staging.Patches);
        Assert.Equal("PATCH", patch);
        Assert.Equal(StagingPatchApplyTarget.Index, target);
        Assert.True(reverse);
    }

    [Fact]
    public async Task A_status_that_cannot_be_read_shows_an_error_instead_of_ending_the_app()
    {
        host.Status.Failure = new GitError(["status"], 128, "fatal: unable to read the index");

        await host.Operations.DiscardAllUnstagedAsync();
        await host.Operations.StashStagedAsync();

        Assert.Equal(2, host.Dialogs.Errors.Count);
        Assert.Contains("unable to read the index", host.Dialogs.Errors[0].Message, StringComparison.Ordinal);
        Assert.Empty(host.Staging.Calls);
        Assert.Empty(host.Stash.Pushes);
    }

    [Fact]
    public async Task A_clean_preview_that_fails_shows_an_error_and_deletes_nothing()
    {
        host.Staging.PreviewFailure = new GitError(["clean"], 128, "fatal: not a git repository");

        await host.Operations.CleanUntrackedAsync();

        Assert.Single(host.Dialogs.Errors);
        Assert.Empty(host.Dialogs.Dangers);
        Assert.DoesNotContain("clean", host.Staging.Calls);
    }

    [Fact]
    public async Task Does_nothing_without_a_repository()
    {
        host.Workspace.Close();

        await host.Operations.StageAllAsync();

        Assert.Empty(host.Staging.Calls);
    }

    private sealed record ErrorMessage(string Title, string Message);
}
