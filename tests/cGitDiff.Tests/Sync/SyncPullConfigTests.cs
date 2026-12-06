using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

/// <summary>The merge and rebase steps of a pull keep honouring the user's pull.* git config, read through the client.</summary>
public sealed class SyncPullConfigTests : SyncRemoteFixture
{
    private const string Lines = "l1\nl2\nl3\nl4\nl5\nl6\nl7\nl8\nl9\nl10\n";

    [Theory]
    [InlineData("only", "--ff-only")]
    [InlineData("ONLY", "--ff-only")]
    [InlineData("false", "--no-ff")]
    [InlineData("no", "--no-ff")]
    [InlineData("0", "--no-ff")]
    [InlineData("true", "--ff")]
    [InlineData("yes", "--ff")]
    [InlineData("on", "--ff")]
    [InlineData("1", "--ff")]
    [InlineData("  only  ", "--ff-only")]
    [InlineData("sometimes", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Pull_ff_values_map_to_the_merge_switches(string? value, string? expected)
    {
        Assert.Equal(expected, SyncPullConfig.FastForwardSwitchOf(value));
    }

    [Theory]
    [InlineData("merges", true)]
    [InlineData("Merges", true)]
    [InlineData("true", false)]
    [InlineData("interactive", false)]
    [InlineData(null, false)]
    public void Only_pull_rebase_merges_asks_for_rebase_merges(string? value, bool expected)
    {
        Assert.Equal(expected, SyncPullConfig.IsRebaseMerges(value));
    }

    [Fact]
    public async Task Pull_ff_false_makes_a_merge_commit_even_when_a_fast_forward_is_possible()
    {
        TeammatePushes("theirs.txt");
        Repo.Git("config", "pull.ff", "false");
        RepoContext context = await Ops.OpenAsync(Repo);

        MergeOperationOutcome outcome = await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(Repo, "HEAD"));
    }

    [Fact]
    public async Task Without_the_config_the_same_pull_fast_forwards()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        Assert.Equal(theirs, Repo.Head);
    }

    [Fact]
    public async Task Pull_ff_only_refuses_to_merge_diverged_branches()
    {
        Repo.CommitFile("local.txt", "mine\n", "local work");
        GitObjectId head = Repo.Head;
        TeammatePushes("theirs.txt");
        Repo.Git("config", "pull.ff", "only");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None));

        Assert.Equal(head, Repo.Head);
    }

    [Fact]
    public async Task Pull_ff_true_asks_the_merge_for_a_fast_forward_and_the_config_is_read_through_the_client()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        Repo.Git("config", "pull.ff", "true");
        (SyncService sync, List<GitRequest> requests) = RecordingSync();
        RepoContext context = await Ops.OpenAsync(Repo);

        await sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        GitRequest merge = SingleRequest(requests, "merge");
        Assert.Contains("--ff", merge.Args);
        Assert.DoesNotContain("--no-ff", merge.Args);
        Assert.Equal(theirs, Repo.Head);
        string[] configReads = [.. Snapshot(requests).Where(request => request.Args.Count > 1 && request.Args[0] == "config").Select(request => string.Join(' ', request.Args))];
        Assert.Contains("config --get pull.ff", configReads);
        Assert.Contains("config --get pull.rebase", configReads);
        Assert.Contains("config --type=bool --get pull.autostash", configReads);
    }

    [Fact]
    public async Task The_ff_only_mode_the_user_picked_wins_over_pull_ff_false()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        Repo.Git("config", "pull.ff", "false");
        (SyncService sync, List<GitRequest> requests) = RecordingSync();
        RepoContext context = await Ops.OpenAsync(Repo);

        await sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None);

        GitRequest merge = SingleRequest(requests, "merge");
        Assert.Contains("--ff-only", merge.Args);
        Assert.DoesNotContain("--no-ff", merge.Args);
        Assert.Equal(theirs, Repo.Head);
    }

    [Fact]
    public async Task Pull_rebase_merges_keeps_a_local_merge_commit_when_the_pull_rebases()
    {
        GitObjectId theirs = DivergeWithALocalMergeCommit();
        Repo.Git("config", "pull.rebase", "merges");
        RepoContext context = await Ops.OpenAsync(Repo);

        MergeOperationOutcome outcome = await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(Repo, "HEAD"));
        Assert.Equal(0, Repo.TryGit("merge-base", "--is-ancestor", theirs.ToString(), "HEAD").ExitCode);
    }

    [Fact]
    public async Task Without_the_config_a_rebasing_pull_flattens_the_local_merge_commit()
    {
        DivergeWithALocalMergeCommit();
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None);

        Assert.Equal(1, OpsScenarios.ParentCount(Repo, "HEAD"));
    }

    [Fact]
    public async Task Pull_autostash_carries_local_changes_across_the_merge_step()
    {
        PrepareOverlappingEdits();
        Repo.Git("config", "pull.autostash", "true");
        RepoContext context = await Ops.OpenAsync(Repo);

        MergeOperationOutcome outcome = await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        AssertBothEditsArePresentAndNothingIsLeftStashed();
    }

    [Fact]
    public async Task Pull_autostash_carries_local_changes_across_the_rebase_step()
    {
        PrepareOverlappingEdits();
        Repo.Git("config", "pull.autostash", "true");
        RepoContext context = await Ops.OpenAsync(Repo);

        MergeOperationOutcome outcome = await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        AssertBothEditsArePresentAndNothingIsLeftStashed();
    }

    [Fact]
    public async Task Without_pull_autostash_the_same_local_changes_stop_the_merge_step()
    {
        PrepareOverlappingEdits();
        RepoContext context = await Ops.OpenAsync(Repo);

        await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None));
    }

    private GitObjectId DivergeWithALocalMergeCommit()
    {
        Repo.CheckoutNew("side");
        Repo.CommitFile("side.txt", "side\n", "side work");
        Repo.Checkout("main");
        Repo.CommitFile("main.txt", "main\n", "main work");
        Repo.Git("merge", "--no-ff", "--no-edit", "side");
        return TeammatePushes("theirs.txt");
    }

    // The teammate edits the first line of a file and the user the last, so only git's own stash around the step lets the pull through.
    private void PrepareOverlappingEdits()
    {
        Repo.CommitFile("f.txt", Lines, "add f");
        Repo.Git("push", "origin", "main");
        using (TempRepo other = TempRepo.CloneOf(Origin))
        {
            other.CommitFile("f.txt", Lines.Replace("l1\n", "l1 by teammate\n", StringComparison.Ordinal), "teammate edits f");
            other.Git("push", "origin", "main");
        }

        Repo.Write("f.txt", Lines.Replace("l10\n", "l10 by me\n", StringComparison.Ordinal));
    }

    private void AssertBothEditsArePresentAndNothingIsLeftStashed()
    {
        string file = File.ReadAllText(Path.Combine(Repo.Path, "f.txt")).ReplaceLineEndings("\n");
        Assert.Contains("l1 by teammate\n", file);
        Assert.Contains("l10 by me\n", file);
        Assert.Equal(string.Empty, Repo.Git("stash", "list").Trim());
    }

    private (SyncService Sync, List<GitRequest> Requests) RecordingSync()
    {
        var requests = new List<GitRequest>();
        OpsDecoratedClients clients = OpsDecoratedClients.Recording(Ops.Context.Clients, requests);
        return (new SyncService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, Ops.States))), requests);
    }

    private static List<GitRequest> Snapshot(List<GitRequest> requests)
    {
        lock (requests)
        {
            return [.. requests];
        }
    }

    private static GitRequest SingleRequest(List<GitRequest> requests, string command)
    {
        return Assert.Single(Snapshot(requests), request => request.Args.Count > 0 && request.Args[0] == command);
    }
}
