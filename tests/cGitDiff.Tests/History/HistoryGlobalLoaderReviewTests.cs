using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

/// <summary>The Global loader against real git for the cases the code review found: signature output, an unborn HEAD, a file named head, and a stash listed twice.</summary>
public sealed class HistoryGlobalLoaderReviewTests
{
    private const string FakeGpgScript = "#!/bin/sh\necho \"gpg: Signature made some day\" >&2\necho \"gpg: Can't check signature: No public key\" >&2\nexit 2\n";

    [Fact]
    public async Task A_signed_commit_is_not_lost_when_the_users_config_asks_git_log_to_show_signatures()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        GitObjectId signed = CommitWithFakeSignature(repo, repo.Head, "signed one");
        repo.Git("branch", "signed", signed.ToString());
        string gpg = Path.Combine(repo.Root, "fake-gpg");
        File.WriteAllText(gpg, FakeGpgScript);
        repo.Git("config", "log.showSignature", "true");
        repo.Git("config", "gpg.program", gpg.Replace('\\', '/'));
        Assert.Contains("gpg: Signature made", repo.Git("-c", "log.showSignature=true", "log", "-1", "--format=%H", "signed"), StringComparison.Ordinal);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.True(layout.TryGetRow(signed, out int row));
        Assert.Equal("signed one", layout.Describe(row)!.Subject);
        Assert.Equal(3, layout.RowCount);
    }

    [Fact]
    public async Task The_map_loads_when_head_is_unborn_but_other_branches_have_history()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "tip");
        repo.Git("switch", "--orphan", "fresh");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.True(layout.IsComplete);
        Assert.Equal(2, layout.RowCount);
    }

    [Fact]
    public async Task A_repository_without_any_commit_loads_as_an_empty_map()
    {
        using TempRepo repo = TempRepo.Init();
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.True(layout.IsComplete);
        Assert.Equal(0, layout.RowCount);
    }

    [Fact]
    public async Task A_file_named_head_in_the_worktree_does_not_make_the_revision_ambiguous()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("head", "a file called head", "adds a file named head");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.True(layout.IsComplete);
        Assert.Equal(3, layout.RowCount);
    }

    [Fact]
    public async Task A_stash_that_the_reflog_lists_twice_loads_as_one_stash_node()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "base");
        repo.Write("a.txt", "dirty");
        repo.Git("stash", "push", "-m", "first");
        string older = repo.Git("rev-parse", "stash@{0}");
        repo.Write("a.txt", "dirty again");
        repo.Git("stash", "push", "-m", "second");
        repo.Git("stash", "store", "-m", "again", older);
        Assert.Equal(3, repo.Git("stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, HistoryGlobalRefSet refs) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.True(layout.IsComplete);
        Assert.Equal(2, refs.StashById.Count);
        Assert.Equal(2, layout.GetLegendCounts().Stash);
    }

    private static GitObjectId CommitWithFakeSignature(TempRepo repo, GitObjectId parent, string subject)
    {
        string tree = repo.Git("rev-parse", $"{parent}^{{tree}}");
        string text = $"tree {tree}\nparent {parent}\nauthor T <t@e> 1700000000 +0000\ncommitter T <t@e> 1700000000 +0000\ngpgsig -----BEGIN PGP SIGNATURE-----\n \n fakefake\n -----END PGP SIGNATURE-----\n\n{subject}\n";
        GitResult result = repo.TryGitWithInput(repo.Path, System.Text.Encoding.UTF8.GetBytes(text), "hash-object", "-t", "commit", "-w", "--stdin");
        return GitObjectId.Parse(result.StdoutText.Trim());
    }
}
