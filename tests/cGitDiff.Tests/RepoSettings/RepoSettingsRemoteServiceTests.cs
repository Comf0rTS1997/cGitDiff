using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsRemoteServiceTests : IDisposable
{
    private readonly RepoSettingsRemoteService service;
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public RepoSettingsRemoteServiceTests()
    {
        GitTestContext context = GitTestContext.Shared;
        service = new RepoSettingsRemoteService(context.Clients, new RepoRefService(context.Clients));
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("fetch", "origin");
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task List_returns_each_remote_with_its_url_and_branch_count()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<RepoSettingsRemoteInfo> remotes = await service.ListAsync(context, CancellationToken.None);

        RepoSettingsRemoteInfo remote = Assert.Single(remotes);
        Assert.Equal("origin", remote.Name);
        Assert.Equal(origin.Path, remote.FetchUrl, ignoreCase: true);
        Assert.Null(remote.PushUrl);
        Assert.Equal(1, remote.BranchCount);
    }

    [Fact]
    public async Task Add_creates_a_remote_that_list_shows_sorted_with_its_push_url()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await service.AddAsync(context, "backup", "https://example.com/backup.git", CancellationToken.None);
        repo.Git("config", "remote.backup.pushurl", "https://example.com/push.git");
        IReadOnlyList<RepoSettingsRemoteInfo> remotes = await service.ListAsync(context, CancellationToken.None);

        Assert.Equal(["backup", "origin"], remotes.Select(remote => remote.Name));
        RepoSettingsRemoteInfo backup = remotes[0];
        Assert.Equal("https://example.com/backup.git", backup.FetchUrl);
        Assert.Equal("https://example.com/push.git", backup.PushUrl);
        Assert.Equal(0, backup.BranchCount);
    }

    [Fact]
    public async Task Set_url_changes_the_fetch_url()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await service.SetUrlAsync(context, "origin", "https://example.com/new.git", CancellationToken.None);

        Assert.Equal("https://example.com/new.git", repo.Git("config", "remote.origin.url"));
    }

    [Fact]
    public async Task Rename_moves_the_tracking_branches_and_the_upstream_setting()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await service.RenameAsync(context, "origin", "upstream", CancellationToken.None);

        Assert.Equal("upstream", repo.Git("config", "branch.main.remote"));
        Assert.Contains("refs/remotes/upstream/main", repo.Git("for-each-ref", "--format=%(refname)", "refs/remotes"));
        Assert.DoesNotContain("refs/remotes/origin/main", repo.Git("for-each-ref", "--format=%(refname)", "refs/remotes"));
    }

    [Fact]
    public async Task Tracking_branches_lists_the_local_branches_that_use_the_remote()
    {
        repo.Branch("feature");
        repo.Git("branch", "--set-upstream-to=origin/main", "feature");
        repo.Git("branch", "other");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> branches = await service.GetTrackingBranchesAsync(context, "origin", CancellationToken.None);

        Assert.Equal(["feature", "main"], branches);
    }

    [Fact]
    public async Task Tracking_branches_of_a_remote_nobody_uses_is_empty()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> branches = await service.GetTrackingBranchesAsync(context, "elsewhere", CancellationToken.None);

        Assert.Empty(branches);
    }

    [Fact]
    public async Task Prune_preview_lists_the_stale_branch_and_prune_deletes_it()
    {
        repo.Git("push", "origin", "main:feature");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "feature");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> preview = await service.PreviewPruneAsync(context, "origin", CancellationToken.None);

        Assert.Equal(["origin/feature"], preview);
        Assert.Contains("origin/feature", repo.Git("branch", "--remotes"));

        await service.PruneAsync(context, "origin", CancellationToken.None);

        Assert.DoesNotContain("origin/feature", repo.Git("branch", "--remotes"));
    }

    [Fact]
    public async Task Remove_deletes_the_remote_its_branches_and_the_upstream_setting()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await service.RemoveAsync(context, "origin", CancellationToken.None);

        Assert.Empty(await service.ListAsync(context, CancellationToken.None));
        Assert.Equal(string.Empty, repo.TryGit("config", "branch.main.remote").StdoutText.Trim());
        Assert.Equal(string.Empty, repo.Git("branch", "--remotes"));
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("")]
    public async Task Add_refuses_a_name_that_is_empty_or_looks_like_an_option(string name)
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.AddAsync(context, name, "https://example.com/x.git", CancellationToken.None));
    }

    [Fact]
    public void Parser_keeps_a_dotted_remote_name_whole()
    {
        const string output = "remote.my.fork.url\nhttps://example.com/f.git\0remote.my.fork.fetch\n+refs/heads/*:refs/remotes/my.fork/*\0";

        IReadOnlyList<RepoSettingsRemoteInfo> remotes = RepoSettingsRemoteConfigParser.ParseRemotes(output, new Dictionary<string, int> { ["my.fork"] = 7 });

        RepoSettingsRemoteInfo remote = Assert.Single(remotes);
        Assert.Equal("my.fork", remote.Name);
        Assert.Equal("https://example.com/f.git", remote.FetchUrl);
        Assert.Equal(7, remote.BranchCount);
    }

    [Fact]
    public void Parser_keeps_a_remote_that_has_only_a_fetch_refspec()
    {
        IReadOnlyList<RepoSettingsRemoteInfo> remotes = RepoSettingsRemoteConfigParser.ParseRemotes("remote.bare.fetch\n+refs/heads/*:refs/remotes/bare/*\0", new Dictionary<string, int>());

        RepoSettingsRemoteInfo remote = Assert.Single(remotes);
        Assert.Equal("bare", remote.Name);
        Assert.Null(remote.FetchUrl);
    }

    [Fact]
    public async Task Prune_preview_agrees_with_git_remote_prune_dry_run_for_several_stale_branches()
    {
        foreach (string branch in new[] { "gone", "team/also-gone", "kept" })
        {
            repo.Git("push", "origin", "main:" + branch);
        }

        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        origin.Git("branch", "-D", "team/also-gone");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> preview = await service.PreviewPruneAsync(context, "origin", CancellationToken.None);

        Assert.Equal(["origin/gone", "origin/team/also-gone"], preview);
        Assert.Equal(DryRunOracle("origin"), preview);
    }

    [Fact]
    public async Task Prune_preview_follows_a_renamed_fetch_refspec()
    {
        repo.Git("push", "origin", "main:topic");
        repo.Git("remote", "add", "mirror", origin.Path);
        repo.Git("config", "remote.mirror.fetch", "+refs/heads/*:refs/remotes/mirror/heads/*");
        repo.Git("fetch", "mirror");
        origin.Git("branch", "-D", "topic");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> preview = await service.PreviewPruneAsync(context, "mirror", CancellationToken.None);

        Assert.Equal(["mirror/heads/topic"], preview);
        Assert.Equal(DryRunOracle("mirror"), preview);
    }

    [Fact]
    public async Task Prune_preview_leaves_refs_alone_that_no_fetch_refspec_maps()
    {
        repo.Git("config", "remote.origin.fetch", "+refs/heads/main:refs/remotes/origin/main");
        repo.Git("update-ref", "refs/remotes/origin/zombie", repo.Head.ToString());
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> preview = await service.PreviewPruneAsync(context, "origin", CancellationToken.None);

        Assert.Empty(preview);
        Assert.Equal(DryRunOracle("origin"), preview);
    }

    [Fact]
    public async Task Prune_preview_never_lists_the_remote_head_symref()
    {
        repo.Git("push", "origin", "main:side");
        repo.Git("fetch", "origin");
        repo.Git("remote", "set-head", "origin", "side");
        origin.Git("branch", "-D", "side");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        IReadOnlyList<string> preview = await service.PreviewPruneAsync(context, "origin", CancellationToken.None);

        Assert.Equal(["origin/side"], preview);
    }

    [Fact]
    public async Task Prune_preview_of_an_unreachable_remote_throws_the_git_error()
    {
        repo.Git("remote", "add", "dead", Path.Combine(repo.Root, "does-not-exist"));
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);

        await Assert.ThrowsAsync<GitError>(() => service.PreviewPruneAsync(context, "dead", CancellationToken.None));
    }

    [Fact]
    public void Stale_finder_uses_the_default_refspec_when_none_is_configured()
    {
        IReadOnlyList<string> stale = RepoSettingsRemoteStaleBranches.Find(
            "origin",
            [],
            ["refs/remotes/origin/HEAD", "refs/remotes/origin/main", "refs/remotes/origin/gone"],
            new HashSet<string> { "refs/heads/main" });

        Assert.Equal(["origin/gone"], stale);
    }

    [Fact]
    public void Stale_finder_maps_exact_refspecs_with_short_sources_and_skips_negative_ones()
    {
        IReadOnlyList<string> stale = RepoSettingsRemoteStaleBranches.Find(
            "origin",
            ["+main:refs/remotes/origin/trunk", "^refs/heads/skip", "+refs/tags/*:refs/remotes/origin/tags/*"],
            ["refs/remotes/origin/trunk", "refs/remotes/origin/tags/v1", "refs/remotes/origin/tags/v2", "refs/remotes/origin/unmapped"],
            new HashSet<string> { "refs/heads/main", "refs/tags/v1" });

        Assert.Equal(["origin/tags/v2"], stale);
    }

    private IReadOnlyList<string> DryRunOracle(string remote)
    {
        string output = repo.Git("remote", "prune", "--dry-run", remote);
        return [.. output.Split('\n').Where(line => line.Contains("[would prune]")).Select(line => line[(line.IndexOf("]", StringComparison.Ordinal) + 1)..].Trim())];
    }
}
