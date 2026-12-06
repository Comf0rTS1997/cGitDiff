using System.Text;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoStateReaderTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly RepoStateReader reader = new();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_clean_repository_has_no_state()
    {
        repo.CommitFile("a.txt", "one\n", "first");

        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.None, state.Kind);
        Assert.False(state.IsInProgress);
        Assert.False(state.IsBisecting);
        Assert.Equal("main", state.Head.BranchName);
        Assert.False(state.IsDetachedHead);
    }

    [Fact]
    public async Task A_merge_stopped_on_a_conflict_is_a_merge_state()
    {
        GitResult merge = repo.CreateMergeConflict("a.txt", "side");
        Assert.NotEqual(0, merge.ExitCode);

        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Merge, state.Kind);
        Assert.True(state.IsInProgress);
    }

    [Fact]
    public async Task A_rebase_stopped_on_a_conflict_reports_progress_branch_and_onto()
    {
        PrepareDivergedBranches("a.txt");
        repo.Checkout("side");

        GitResult rebase = repo.TryGit("rebase", "main");
        Assert.NotEqual(0, rebase.ExitCode);
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Rebase, state.Kind);
        Assert.Equal(1, state.Step);
        Assert.Equal(1, state.Total);
        Assert.Equal("refs/heads/side", state.RebaseHeadName);
        Assert.Equal(GitObjectId.Parse(repo.Git("rev-parse", "main")), state.RebaseOnto);
        Assert.True(state.IsDetachedHead);
    }

    [Fact]
    public async Task A_multi_commit_rebase_reports_the_step_it_stopped_on()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("b.txt", "b1\n", "b1");
        repo.CommitFile("a.txt", "side\n", "conflicting side");
        repo.CommitFile("c.txt", "c\n", "c");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main\n", "main change");
        repo.Checkout("side");

        repo.TryGit("rebase", "main");
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Rebase, state.Kind);
        Assert.Equal(2, state.Step);
        Assert.Equal(3, state.Total);
    }

    [Fact]
    public async Task A_cherry_pick_stopped_on_a_conflict_is_a_cherry_pick_state()
    {
        PrepareDivergedBranches("a.txt");

        GitResult pick = repo.TryGit("cherry-pick", "side");
        Assert.NotEqual(0, pick.ExitCode);
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.CherryPick, state.Kind);
    }

    [Fact]
    public async Task A_revert_stopped_on_a_conflict_is_a_revert_state()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        GitObjectId first = repo.CommitFile("a.txt", "first\n", "first change");
        repo.CommitFile("a.txt", "second\n", "second change");

        GitResult revert = repo.TryGit("revert", first.ToString());
        Assert.NotEqual(0, revert.ExitCode);
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Revert, state.Kind);
    }

    [Fact]
    public async Task A_multi_commit_cherry_pick_is_found_through_the_sequencer()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        GitObjectId good = repo.CommitFile("b.txt", "b\n", "good");
        GitObjectId bad = repo.CommitFile("a.txt", "side\n", "conflicting");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main\n", "main change");

        repo.TryGit("cherry-pick", good.ToString(), bad.ToString());
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.CherryPick, state.Kind);
    }

    [Fact]
    public async Task A_bisect_session_is_reported_when_nothing_else_is_running()
    {
        for (int i = 1; i <= 4; i++)
        {
            repo.CommitFile("a.txt", $"{i}\n", $"commit {i}");
        }

        repo.Git("bisect", "start", "HEAD", "HEAD~3");
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Bisect, state.Kind);
        Assert.True(state.IsBisecting);
        Assert.False(state.IsInProgress);
        Assert.True(state.IsDetachedHead);
    }

    [Fact]
    public async Task A_conflicted_merge_during_a_bisect_keeps_both_facts()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("a.txt", "side\n", "side");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main\n", "main");
        repo.Git("bisect", "start", "main", "main~1");
        repo.TryGit("merge", "side");

        RepoState state = await ReadAsync();

        Assert.True(state.IsBisecting);
        Assert.Equal(RepoStateKind.Merge, state.Kind);
    }

    [Fact]
    public async Task A_git_am_that_stops_is_an_am_state()
    {
        PrepareDivergedBranches("a.txt");
        string patch = repo.Git("format-patch", "-1", "side", "--stdout");
        string patchFile = Path.Combine(repo.Root, "side.patch");
        File.WriteAllText(patchFile, patch + "\n", new UTF8Encoding(false));

        GitResult am = repo.TryGit("am", patchFile);
        Assert.NotEqual(0, am.ExitCode);
        RepoState state = await ReadAsync();

        Assert.Equal(RepoStateKind.Am, state.Kind);
        Assert.True(state.IsInProgress);
    }

    [Fact]
    public async Task A_detached_head_reports_the_commit()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.CheckoutDetached(first.ToString());

        RepoState state = await ReadAsync();

        Assert.True(state.IsDetachedHead);
        Assert.Null(state.Head.BranchName);
        Assert.Equal(first, state.Head.Id);
        Assert.Equal(RepoStateKind.None, state.Kind);
    }

    [Fact]
    public async Task A_linked_worktree_has_its_own_state_apart_from_the_main_one()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.AddWorktree("linked", "side", true);
        string linked = repo.WorktreePath("linked");
        repo.GitIn(linked, "commit", "--allow-empty", "-m", "on side");
        File.WriteAllText(Path.Combine(linked, "a.txt"), "side\n");
        repo.GitIn(linked, "commit", "-am", "side change");
        repo.CommitFile("a.txt", "main\n", "main change");
        repo.TryGitIn(linked, "merge", "main");

        RepoState linkedState = await reader.ReadAsync(await context.OpenAsync(linked), CancellationToken.None);
        RepoState mainState = await ReadAsync();

        Assert.Equal(RepoStateKind.Merge, linkedState.Kind);
        Assert.Equal(RepoStateKind.None, mainState.Kind);
        Assert.Equal("side", linkedState.Head.BranchName);
    }

    private void PrepareDivergedBranches(string path)
    {
        repo.CommitFile(path, "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(path, "side\n", "side change");
        repo.Checkout("main");
        repo.CommitFile(path, "main\n", "main change");
    }

    private async Task<RepoState> ReadAsync()
    {
        return await reader.ReadAsync(await context.OpenAsync(repo.Path), CancellationToken.None);
    }
}
