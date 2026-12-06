using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Merge;

public sealed class MergeSnapshotTests
{
    private static readonly GitObjectId Head = GitObjectId.Parse("0123456789abcdef0123456789abcdef01234567");

    [Fact]
    public void A_new_unfinished_operation_counts_as_a_stop()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.None, 0, 0, false);
        MergeSnapshot after = Snapshot(RepoStateKind.Merge, 0, 0, true);

        Assert.True(after.StoppedSince(before));
    }

    [Fact]
    public void An_operation_that_was_already_open_and_did_not_move_is_not_a_new_stop()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.Rebase, 1, 3, true);
        MergeSnapshot after = Snapshot(RepoStateKind.Rebase, 1, 3, true);

        Assert.False(after.StoppedSince(before));
    }

    [Fact]
    public void A_rebase_that_advanced_to_the_next_step_and_stopped_again_is_a_stop()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.Rebase, 1, 3, false);
        MergeSnapshot after = Snapshot(RepoStateKind.Rebase, 2, 3, true);

        Assert.True(after.StoppedSince(before));
    }

    [Fact]
    public void An_operation_that_finished_is_not_a_stop()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.Merge, 0, 0, false);
        MergeSnapshot after = Snapshot(RepoStateKind.None, 0, 0, false);

        Assert.False(after.StoppedSince(before));
    }

    [Fact]
    public void New_unmerged_paths_are_a_stop_even_without_operation_state()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.None, 0, 0, false);
        MergeSnapshot after = Snapshot(RepoStateKind.None, 0, 0, true);

        Assert.True(after.StoppedSince(before));
    }

    [Fact]
    public void Unmerged_paths_that_were_there_before_are_not_a_new_stop()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.None, 0, 0, true);
        MergeSnapshot after = Snapshot(RepoStateKind.None, 0, 0, true);

        Assert.False(after.StoppedSince(before));
    }

    [Fact]
    public void A_bisect_in_progress_is_not_an_operation_that_stops_a_merge()
    {
        MergeSnapshot before = Snapshot(RepoStateKind.None, 0, 0, false);
        MergeSnapshot after = Snapshot(RepoStateKind.Bisect, 0, 0, false);

        Assert.False(after.IsOperationInProgress);
        Assert.False(after.StoppedSince(before));
    }

    private static MergeSnapshot Snapshot(RepoStateKind kind, int step, int total, bool unmerged)
    {
        return new MergeSnapshot(kind, step, total, Head, unmerged);
    }
}
