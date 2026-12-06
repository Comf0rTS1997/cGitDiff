using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Repo;

/// <summary>The details the state bars need from an unfinished operation, read from real git.</summary>
public sealed class RepoOperationReaderTests : IDisposable
{
    private const string SequenceEditorVariable = "GIT_SEQUENCE_EDITOR";
    private const string PickToEdit = "sed -i 's/^pick /edit /'";

    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoOperationReader reader;

    public RepoOperationReaderTests()
    {
        reader = new RepoOperationReader(ops.Context.Clients);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Theory]
    [InlineData("Merge branch 'side'", "side")]
    [InlineData("Merge branch 'side'\n\n# Conflicts:\n#\ta.txt", "side")]
    [InlineData("Merge remote-tracking branch 'origin/fix' into main", "origin/fix")]
    [InlineData("Merge tag 'v1.0'", "v1.0")]
    [InlineData("Merge commit 'abc1234'", "abc1234")]
    [InlineData("Merge", null)]
    [InlineData("Merge branch ''", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_merge_head_name_is_what_git_quoted_in_the_merge_message(string? message, string? expected)
    {
        Assert.Equal(expected, RepoOperationReader.MergeHeadNameOf(message));
    }

    [Theory]
    [InlineData("refs/heads/feature/x", "feature/x")]
    [InlineData("refs/heads/main", "main")]
    [InlineData("detached HEAD", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_rebased_branch_is_the_head_name_without_its_ref_prefix(string? headName, string? expected)
    {
        Assert.Equal(expected, RepoOperationReader.BranchOf(headName));
    }

    [Fact]
    public async Task A_rebase_stopped_on_a_conflict_names_the_branch_the_onto_commit_and_the_stopped_commit()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId mainTip = repo.Head;
        repo.Checkout("side");
        GitObjectId sideTip = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        RepoOperationDetails details = await ReadAsync(context);

        Assert.Equal("side", details.RebaseBranch);
        AssertCommit(details.RebaseOnto, mainTip, "main edit");
        AssertCommit(details.StoppedCommit, sideTip, "side edit");
        Assert.Null(details.MergeHead);
        Assert.Null(details.MergeHeadName);
    }

    [Fact]
    public async Task A_rebase_stopped_at_an_edit_names_the_commit_it_stopped_at()
    {
        repo.CommitFile("a.txt", "1\n", "one");
        GitObjectId two = repo.CommitFile("b.txt", "2\n", "two");
        repo.CommitFile("c.txt", "3\n", "three");
        RepoContext context = await ops.OpenAsync(repo);
        GitRequest start = GitRequest.Write(repo.Path, "rebase", "-i", "HEAD~2") with { Environment = new Dictionary<string, string?> { [SequenceEditorVariable] = PickToEdit } };
        await ops.Context.Runner.ExecuteAsync(start, CancellationToken.None);

        RepoOperationDetails details = await ReadAsync(context);

        Assert.Equal("main", details.RebaseBranch);
        AssertCommit(details.StoppedCommit, two, "two");
        Assert.NotNull(details.RebaseOnto);
        Assert.Equal("one", details.RebaseOnto.Subject);
    }

    [Fact]
    public async Task A_cherry_pick_stopped_on_a_conflict_names_the_commit_it_is_applying()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId sideTip = GitObjectId.Parse(repo.Git("rev-parse", "side"));
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.CherryPickAsync(context, sideTip, CancellationToken.None);

        RepoOperationDetails details = await ReadAsync(context);

        AssertCommit(details.StoppedCommit, sideTip, "side edit");
        Assert.Null(details.RebaseBranch);
        Assert.Null(details.RebaseOnto);
        Assert.Null(details.MergeHead);
    }

    [Fact]
    public async Task A_revert_stopped_on_a_conflict_names_the_commit_it_is_reverting()
    {
        repo.CommitFile("f.txt", "1\n", "first");
        GitObjectId second = repo.CommitFile("f.txt", "2\n", "second");
        repo.CommitFile("f.txt", "3\n", "third");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RevertAsync(context, second, CancellationToken.None);

        RepoOperationDetails details = await ReadAsync(context);

        AssertCommit(details.StoppedCommit, second, "second");
        Assert.Null(details.RebaseBranch);
        Assert.Null(details.MergeHead);
    }

    [Fact]
    public async Task A_merge_with_conflicts_names_the_merged_branch_and_its_commit()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId sideTip = GitObjectId.Parse(repo.Git("rev-parse", "side"));
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        RepoOperationDetails details = await ReadAsync(context);

        Assert.Equal("side", details.MergeHeadName);
        AssertCommit(details.MergeHead, sideTip, "side edit");
        Assert.Null(details.StoppedCommit);
        Assert.Null(details.RebaseBranch);
    }

    [Fact]
    public async Task With_no_operation_every_piece_is_null_and_git_is_not_asked()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        var requests = new List<GitRequest>();
        var recording = new RepoOperationReader(OpsDecoratedClients.Recording(ops.Context.Clients, requests));
        RepoContext context = await ops.OpenAsync(repo);
        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);

        RepoOperationDetails details = await recording.ReadAsync(context, state, CancellationToken.None);

        Assert.Equal(RepoOperationDetails.None, details);
        Assert.Empty(requests);
    }

    [Fact]
    public async Task A_bisect_is_not_an_operation_that_stops_so_every_piece_is_null()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.CommitFile("a.txt", "2\n", "second");
        repo.Git("bisect", "start");
        RepoContext context = await ops.OpenAsync(repo);

        RepoOperationDetails details = await ReadAsync(context);

        Assert.Equal(RepoOperationDetails.None, details);
    }

    [Fact]
    public async Task An_onto_commit_git_does_not_know_is_null_and_the_rest_is_still_read()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        GitObjectId sideTip = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);
        File.WriteAllText(Path.Combine(context.GitDir, "rebase-merge", "onto"), new string('a', 40) + "\n");

        RepoOperationDetails details = await ReadAsync(context);

        Assert.Null(details.RebaseOnto);
        Assert.Equal("side", details.RebaseBranch);
        AssertCommit(details.StoppedCommit, sideTip, "side edit");
    }

    [Fact]
    public async Task A_files_repository_needs_one_git_call_for_all_the_short_ids_and_subjects()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);
        var requests = new List<GitRequest>();
        var recording = new RepoOperationReader(OpsDecoratedClients.Recording(ops.Context.Clients, requests));
        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);

        RepoOperationDetails details = await recording.ReadAsync(context, state, CancellationToken.None);

        Assert.NotNull(details.StoppedCommit);
        Assert.NotNull(details.RebaseOnto);
        GitRequest only = Assert.Single(requests);
        Assert.Equal("log", only.Args[0]);
    }

    [Fact]
    public async Task A_reftable_repository_keeps_its_pseudo_refs_in_its_tables_and_git_is_asked_for_them()
    {
        using TempRepo reftable = TempRepo.InitReftable();
        OpsScenarios.DivergeOnOneFile(reftable, "side");
        GitObjectId sideTip = GitObjectId.Parse(reftable.Git("rev-parse", "side"));
        RepoContext context = await ops.OpenAsync(reftable);
        await ops.Merges.CherryPickAsync(context, sideTip, CancellationToken.None);
        var states = new RepoStateReader(ops.Context.Clients);
        RepoState state = await states.ReadAsync(context, CancellationToken.None);

        RepoOperationDetails details = await reader.ReadAsync(context, state, CancellationToken.None);

        Assert.Equal(RepoStateKind.CherryPick, state.Kind);
        AssertCommit(details.StoppedCommit, sideTip, "side edit", reftable);
    }

    private async Task<RepoOperationDetails> ReadAsync(RepoContext context)
    {
        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);
        return await reader.ReadAsync(context, state, CancellationToken.None);
    }

    private void AssertCommit(RepoOperationCommit? commit, GitObjectId id, string subject)
    {
        AssertCommit(commit, id, subject, repo);
    }

    private static void AssertCommit(RepoOperationCommit? commit, GitObjectId id, string subject, TempRepo owner)
    {
        Assert.NotNull(commit);
        Assert.Equal(id, commit.Id);
        Assert.Equal(subject, commit.Subject);
        Assert.Equal(owner.Git("rev-parse", "--short", id.ToString()), commit.ShortId);
    }
}
