using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

/// <summary>The default branch's history is classed Default on the Global map, whatever the repository looks like.</summary>
public sealed class HistoryGlobalDefaultBranchTests
{
    private const string Feature = "feature";

    [Fact]
    public async Task A_repository_without_a_remote_classes_main_as_default_while_standing_on_a_feature_branch()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Checkout(Feature);

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(repo);

        AssertDefault(classes, history.Main);
        Assert.Equal(HistoryGlobalNodeClass.Current, classes[history.FeatureTip]);
    }

    [Fact]
    public async Task Standing_on_the_default_branch_classes_its_history_as_default_and_the_other_branch_as_other()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(repo);

        AssertDefault(classes, history.Main);
        Assert.Equal(HistoryGlobalNodeClass.Other, classes[history.FeatureTip]);
    }

    [Fact]
    public async Task A_default_branch_called_master_is_found_without_a_remote()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "-m", "main", "master");
        repo.Checkout(Feature);

        AssertDefault(await ClassesAsync(repo), history.Main);
    }

    [Fact]
    public async Task A_clone_takes_the_default_branch_from_origin_head()
    {
        using TempRepo origin = TempRepo.Init();
        History history = BuildHistory(origin);
        using TempRepo clone = TempRepo.CloneOf(origin);
        clone.Checkout(Feature);

        AssertDefault(await ClassesAsync(clone), history.Main);
    }

    [Fact]
    public async Task A_default_branch_that_exists_only_on_the_remote_is_still_found_through_origin_head()
    {
        using TempRepo origin = TempRepo.Init();
        History history = BuildHistory(origin);
        using TempRepo clone = TempRepo.CloneOf(origin);
        clone.Checkout(Feature);
        clone.Git("branch", "-D", "main");

        AssertDefault(await ClassesAsync(clone), history.Main);
    }

    [Fact]
    public async Task A_remote_default_branch_is_found_without_origin_head_and_without_a_local_copy()
    {
        using TempRepo origin = TempRepo.Init();
        History history = BuildHistory(origin);
        using TempRepo clone = TempRepo.CloneOf(origin);
        clone.Checkout(Feature);
        clone.Git("branch", "-D", "main");
        clone.Git("remote", "set-head", "origin", "-d");

        AssertDefault(await ClassesAsync(clone), history.Main);
    }

    [Fact]
    public async Task A_default_branch_called_develop_is_found_when_main_and_master_do_not_exist()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "-m", "main", "develop");
        repo.Checkout(Feature);

        AssertDefault(await ClassesAsync(repo), history.Main);
    }

    [Fact]
    public async Task With_master_and_develop_and_no_origin_head_develop_is_the_default()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "-m", "main", "master");
        GitObjectId developOnly = AddDevelop(repo, history);
        repo.Checkout(Feature);

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(repo);

        Assert.Equal(HistoryGlobalNodeClass.Default, classes[developOnly]);
        Assert.Equal(HistoryGlobalNodeClass.Other, classes[history.Main[2]]);
        Assert.Equal("refs/heads/develop", (await RefsAsync(repo)).DefaultBranch);
    }

    [Fact]
    public async Task Origin_head_pointing_at_main_beats_a_develop_branch()
    {
        using TempRepo origin = TempRepo.Init();
        History history = BuildHistory(origin);
        GitObjectId developOnly = AddDevelop(origin, history);
        origin.Checkout("main");
        using TempRepo clone = TempRepo.CloneOf(origin);
        clone.Checkout(Feature);

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(clone);

        AssertDefault(classes, history.Main);
        Assert.Equal(HistoryGlobalNodeClass.Other, classes[developOnly]);
        Assert.Equal("refs/remotes/origin/main", (await RefsAsync(clone)).DefaultBranch);
    }

    [Fact]
    public async Task A_repository_with_only_develop_has_develop_as_the_default()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "-m", "main", "develop");
        repo.Checkout(Feature);

        AssertDefault(await ClassesAsync(repo), history.Main);
        Assert.Equal("refs/heads/develop", (await RefsAsync(repo)).DefaultBranch);
    }

    [Fact]
    public async Task Main_and_master_without_develop_pick_main()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "master", history.Main[1].ToString());
        repo.Checkout(Feature);

        AssertDefault(await ClassesAsync(repo), history.Main);
        Assert.Equal("refs/heads/main", (await RefsAsync(repo)).DefaultBranch);
    }

    [Fact]
    public async Task The_map_and_the_repository_refs_agree_on_the_default_branch_in_every_shape()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        AddDevelop(repo, history);
        repo.Git("branch", "master", history.Main[1].ToString());

        RepoRefs refs = await RefsAsync(repo);

        string? full = refs.DefaultBranch;
        Assert.NotNull(full);
        Assert.Equal(RepoDefaultBranch.ShortNameOf(full), HistoryGlobalRefSetBuilder.DefaultBranchNameOf(refs));
        Assert.Equal(full, RepoDefaultBranch.Resolve(refs));
    }

    [Fact]
    public async Task The_map_follows_the_branch_the_repository_setting_names_and_goes_back_to_auto_when_it_is_reset()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        GitObjectId developOnly = AddDevelop(repo, history);
        repo.Checkout(Feature);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var service = new RepoDefaultBranchService(repo.Context.Clients);

        await service.SetAsync(context, "main", CancellationToken.None);
        Dictionary<GitObjectId, HistoryGlobalNodeClass> configured = await ClassesAsync(repo);
        await service.ResetToAutoAsync(context, CancellationToken.None);
        Dictionary<GitObjectId, HistoryGlobalNodeClass> auto = await ClassesAsync(repo);

        AssertDefault(configured, history.Main);
        Assert.NotEqual(HistoryGlobalNodeClass.Default, configured[developOnly]);
        Assert.Equal(HistoryGlobalNodeClass.Default, auto[developOnly]);
        Assert.NotEqual(HistoryGlobalNodeClass.Default, auto[history.Main[2]]);
    }

    [Fact]
    public async Task A_repository_whose_default_branch_cannot_be_found_shows_no_default_and_no_error()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.Git("branch", "-m", "main", "trunk");
        repo.Checkout(Feature);

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(repo);

        Assert.DoesNotContain(classes.Values, nodeClass => nodeClass == HistoryGlobalNodeClass.Default);
        Assert.Equal(HistoryGlobalNodeClass.Other, classes[history.Main[2]]);
    }

    [Fact]
    public async Task A_detached_head_does_not_hide_the_default_branch()
    {
        using TempRepo repo = TempRepo.Init();
        History history = BuildHistory(repo);
        repo.CheckoutDetached(history.FeatureTip.ToString());

        AssertDefault(await ClassesAsync(repo), history.Main);
    }

    [Fact]
    public async Task A_reftable_repository_classes_the_default_branch_too()
    {
        using TempRepo repo = TempRepo.InitReftable();
        History history = BuildHistory(repo);
        repo.Checkout(Feature);

        AssertDefault(await ClassesAsync(repo), history.Main);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_history_with_merges_across_several_batches_classes_exactly_what_main_reaches_as_default(bool standOnAnotherBranch)
    {
        const int Commits = 1500;
        using TempRepo repo = TempRepo.Init();
        repo.ImportGeneratedHistory(Commits);

        if (standOnAnotherBranch)
        {
            string other = Lines(repo.Git("for-each-ref", "refs/heads", "--format=%(refname:short)")).First(name => name != "main");
            repo.Checkout(other);
        }

        string[] reachable = Lines(repo.Git("rev-list", "main"));

        Dictionary<GitObjectId, HistoryGlobalNodeClass> classes = await ClassesAsync(repo);

        Assert.True(reachable.Length > 1000);
        Assert.Equal(reachable.Length, classes.Count(pair => pair.Value == HistoryGlobalNodeClass.Default));
        Assert.All(reachable, id => Assert.Equal(HistoryGlobalNodeClass.Default, classes[GitObjectId.Parse(id)]));
    }

    private static async Task<RepoRefs> RefsAsync(TempRepo repo)
    {
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        return await new RepoRefService(repo.Context.Clients).GetRefsAsync(context, CancellationToken.None);
    }

    private static GitObjectId AddDevelop(TempRepo repo, History history)
    {
        repo.Git("checkout", "-q", "-b", "develop", history.Main[1].ToString());
        GitObjectId tip = repo.CommitFile("d.txt", "1", "develop only");
        repo.Git("checkout", "-q", "-");
        return tip;
    }

    private static string[] Lines(string output)
    {
        return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static void AssertDefault(Dictionary<GitObjectId, HistoryGlobalNodeClass> classes, IEnumerable<GitObjectId> ids)
    {
        foreach (GitObjectId id in ids)
        {
            Assert.Equal(HistoryGlobalNodeClass.Default, classes[id]);
        }
    }

    private static async Task<Dictionary<GitObjectId, HistoryGlobalNodeClass>> ClassesAsync(TempRepo repo)
    {
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);
        using HistoryGlobalLayout owned = layout;
        var classes = new Dictionary<GitObjectId, HistoryGlobalNodeClass>();

        for (int row = 0; row < owned.RowCount; row++)
        {
            HistoryGlobalNodeInfo info = owned.Describe(row)!;
            classes[info.Id] = info.Class;
        }

        return classes;
    }

    private static History BuildHistory(TempRepo repo)
    {
        GitObjectId root = repo.CommitFile("a.txt", "1", "root");
        GitObjectId second = repo.CommitFile("a.txt", "2", "second");
        repo.CheckoutNew(Feature);
        repo.CommitFile("f.txt", "1", "feature one");
        GitObjectId featureTip = repo.CommitFile("f.txt", "2", "feature two");
        repo.Checkout("main");
        GitObjectId third = repo.CommitFile("a.txt", "3", "third");
        return new History([root, second, third], featureTip);
    }

    private sealed record History(GitObjectId[] Main, GitObjectId FeatureTip);
}
