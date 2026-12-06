using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

/// <summary>Regression tests for the code review findings of the Core history engine, each against real git.</summary>
public sealed class HistoryReviewFixTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly HistoryServiceHarness harness = HistoryServiceHarness.Create(GitTestContext.Shared);

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Signed_commits_stay_in_the_log_when_the_user_config_shows_signatures()
    {
        HistorySigning.Configure(repo);
        repo.Git("config", "log.showSignature", "true");
        repo.CommitFile("a.txt", "1", "plain");
        HistorySigning.CommitSigned(repo, "b.txt", "signed one");
        GitObjectId head = HistorySigning.CommitSigned(repo, "c.txt", "signed two");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> commits = await harness.StreamAllAsync(context, new HistoryLogQuery());
        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, head, CancellationToken.None);
        HistoryCommitHeader? header = await harness.Service.GetHeaderAsync(context, "HEAD", CancellationToken.None);
        IReadOnlyList<HistoryReflogEntry> reflog = await harness.Service.GetReflogAsync(context, "HEAD", 0, 10, CancellationToken.None);

        Assert.Equal(["signed two", "signed one", "plain"], commits.Select(commit => commit.Subject).ToArray());
        Assert.Equal("signed two", details.Header.Subject);
        Assert.Equal(HistoryCommitSignature.Good, details.Signature);
        Assert.Equal(head, header?.Id);
        Assert.Equal(3, reflog.Count);
    }

    [Fact]
    public async Task A_file_named_head_does_not_make_the_head_scope_ambiguous()
    {
        repo.CommitFile("a.txt", "1", "one");
        repo.Write("head", "just a file");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> commits = await harness.StreamAllAsync(context, new HistoryLogQuery());

        Assert.Equal(["one"], commits.Select(commit => commit.Subject).ToArray());
    }

    [Fact]
    public async Task An_unborn_head_still_lists_every_other_ref_and_gives_an_empty_head_history()
    {
        repo.CommitFile("a.txt", "1", "one");
        repo.CommitFile("b.txt", "2", "two");
        repo.Git("switch", "--orphan", "fresh");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> all = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });
        List<HistoryCommitHeader> head = await harness.StreamAllAsync(context, new HistoryLogQuery());

        Assert.Equal(["two", "one"], all.Select(commit => commit.Subject).ToArray());
        Assert.Empty(head);
    }

    [Fact]
    public async Task Control_characters_that_git_allows_in_names_and_subjects_do_not_shift_the_fields()
    {
        repo.CommitFile("a.txt", "1", "base");
        repo.Git("-c", "user.name=Ann\u001fLee", "-c", "user.email=ann@example.com", "commit", "--allow-empty", "-m", "Fix\u001fsubject\n\nbody line");
        GitObjectId id = repo.Head;
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> commits = await harness.StreamAllAsync(context, new HistoryLogQuery());
        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, id, CancellationToken.None);

        HistoryCommitHeader streamed = commits[0];
        Assert.Equal("Ann\u001fLee", streamed.AuthorName);
        Assert.Equal("ann@example.com", streamed.AuthorEmail);
        Assert.Equal("Fix\u001fsubject", streamed.Subject);
        Assert.True(streamed.AuthorTimeUnix > 0);
        Assert.Equal("Fix\u001fsubject", details.Header.Subject);
        Assert.Equal("Ann\u001fLee", details.Header.AuthorName);
        Assert.Equal("Fix\u001fsubject\n\nbody line", details.Message);
        Assert.Contains("main", details.Refs);
    }
}
