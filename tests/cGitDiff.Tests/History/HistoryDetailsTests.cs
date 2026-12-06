using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

public sealed class HistoryDetailsTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly HistoryServiceHarness harness = HistoryServiceHarness.Create(GitTestContext.Shared);

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Details_hold_the_full_message_refs_and_the_files_of_the_first_parent_diff()
    {
        repo.CommitFile("a.txt", "1", "Subject line\n\nBody line one\nBody line two");
        GitObjectId head = repo.Head;
        repo.Tag("v1");
        harness.Diffs.Changes.Add(new DiffFileChange("a.txt", null, DiffFileChangeStatus.Added, false, null, 1, 1, 0));
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, head, CancellationToken.None);

        Assert.Equal("Subject line\n\nBody line one\nBody line two", details.Message);
        Assert.Equal("Subject line", details.Header.Subject);
        Assert.Equal(head, details.Header.Id);
        Assert.Equal("Test User", details.Header.AuthorName);
        Assert.Contains("main", details.Refs);
        Assert.Contains("HEAD", details.Refs);
        Assert.Contains("tag: v1", details.Refs);
        Assert.Equal(["a.txt"], details.Files.Select(file => file.Path).ToArray());
        Assert.Equal(HistoryCommitSignature.None, details.Signature);
        Assert.False(details.IsSigned);
        Assert.Equal(new DiffTarget.CommitVsFirstParent(head), harness.Diffs.Requested.Single());
    }

    [Fact]
    public async Task A_merge_commit_is_read_against_its_first_parent_and_lists_both_parents()
    {
        repo.CommitFile("a.txt", "1", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("b.txt", "2", "side");
        repo.Checkout("main");
        repo.CommitFile("c.txt", "3", "main");
        repo.Merge("side", true);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, repo.Head, CancellationToken.None);

        Assert.True(details.Header.IsMerge);
        Assert.Equal(2, details.Header.Parents.Length);
        Assert.Equal(new DiffTarget.CommitVsFirstParent(repo.Head), harness.Diffs.Requested.Single());
    }

    [Fact]
    public async Task A_message_with_unicode_survives()
    {
        repo.CommitFile("a.txt", "1", "Zoë fixes 日本語\n\nÅngström ✓");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, repo.Head, CancellationToken.None);

        Assert.Equal("Zoë fixes 日本語\n\nÅngström ✓", details.Message);
    }

    [Fact]
    public async Task A_commit_signed_with_a_trusted_key_reports_a_good_signature()
    {
        HistorySigning.Configure(repo);
        repo.Write("a.txt", "1");
        repo.Git("add", "-A");
        repo.Git("commit", "-S", "-m", "signed work");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryCommitDetails details = await harness.Service.GetDetailsAsync(context, repo.Head, CancellationToken.None);

        Assert.Equal(HistoryCommitSignature.Good, details.Signature);
        Assert.True(details.IsSigned);
    }

    [Fact]
    public async Task A_reflog_entry_with_an_empty_message_is_listed_with_that_empty_message()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1", "first");
        GitObjectId second = repo.CommitFile("b.txt", "2", "second");
        File.AppendAllText(Path.Combine(repo.Path, ".git", "logs", "HEAD"), $"{second} {first} Tool <tool@example.com> 1700000000 +0000\t\n");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        IReadOnlyList<HistoryReflogEntry> entries = await harness.Service.GetReflogAsync(context, "HEAD", 0, 10, CancellationToken.None);

        Assert.Equal(3, entries.Count);
        Assert.Equal(string.Empty, entries[0].Message);
        Assert.Equal(first, entries[0].NewId);
        Assert.Equal(second, entries[0].OldId);
        Assert.StartsWith("commit", entries[1].Message, StringComparison.Ordinal);
        Assert.Equal(first, entries[1].OldId);
    }

    [Fact]
    public async Task Reflog_entries_come_newest_first_with_the_old_id_of_the_entry_before()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1", "first");
        GitObjectId second = repo.CommitFile("b.txt", "2", "second");
        GitObjectId third = repo.CommitFile("c.txt", "3", "third");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        IReadOnlyList<HistoryReflogEntry> entries = await harness.Service.GetReflogAsync(context, "HEAD", 0, 10, CancellationToken.None);

        Assert.Equal([third, second, first], entries.Select(entry => entry.NewId).ToArray());
        Assert.Equal([0, 1, 2], entries.Select(entry => entry.Index).ToArray());
        Assert.Equal(second, entries[0].OldId);
        Assert.Equal(first, entries[1].OldId);
        Assert.True(entries[2].OldId.IsZero);
        Assert.StartsWith("commit", entries[0].Message, StringComparison.Ordinal);
        Assert.True(entries[0].Time > entries[2].Time);
    }

    [Fact]
    public async Task Reflog_pages_continue_where_the_previous_page_ended()
    {
        for (int i = 0; i < 5; i++)
        {
            repo.CommitFile($"f{i}.txt", $"{i}", $"commit {i}");
        }

        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        IReadOnlyList<HistoryReflogEntry> firstPage = await harness.Service.GetReflogAsync(context, "HEAD", 0, 2, CancellationToken.None);
        IReadOnlyList<HistoryReflogEntry> secondPage = await harness.Service.GetReflogAsync(context, "HEAD", 2, 2, CancellationToken.None);

        Assert.Equal(2, firstPage.Count);
        Assert.Equal(2, secondPage.Count);
        Assert.Equal(firstPage[1].OldId, secondPage[0].NewId);
        Assert.Equal([2, 3], secondPage.Select(entry => entry.Index).ToArray());
    }

    [Fact]
    public async Task A_ref_without_a_reflog_gives_an_empty_page()
    {
        repo.CommitFile("a.txt", "1", "first");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        IReadOnlyList<HistoryReflogEntry> entries = await harness.Service.GetReflogAsync(context, "refs/heads/never-existed", 0, 10, CancellationToken.None);

        Assert.Empty(entries);
    }
}
