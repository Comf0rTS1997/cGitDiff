using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the code-review findings in the diff engine; each one runs the real git.</summary>
public sealed class DiffReviewFixCoreTests : IDisposable
{
    private const int FullBlobIdLength = 40;
    private const int BigFileMegabytes = 9;

    private readonly GitTestContext context = new();
    private readonly TempRepo repo;
    private readonly DiffService service;

    public DiffReviewFixCoreTests()
    {
        repo = TempRepo.Init(context);
        service = DiffTestKit.CreateService(context);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    private Task<RepoContext> OpenAsync()
    {
        return context.OpenAsync(repo.Path);
    }

    private async Task<DiffFile> FileAsync(DiffTarget target, string path)
    {
        return await service.GetFileDiffAsync(await OpenAsync(), target, path, DiffOptions.Standard, CancellationToken.None);
    }

    private void SetUpLfs()
    {
        repo.Git("lfs", "install", "--local");
        repo.Write(".gitattributes", "*.lfstxt filter=lfs diff=lfs merge=lfs -text\n");
        repo.Commit("attributes");
    }

    [Fact]
    public async Task The_change_list_asks_git_for_full_blob_ids_so_the_size_lookup_cannot_be_ambiguous()
    {
        repo.CommitFile("a.txt", "1\n", "base");
        repo.Write("a.txt", "2\n");
        RepoContext open = await OpenAsync();

        GitResult result = await context.Clients.For(open).RunAsync(open.ReadRequest(DiffArguments.ForChangeList([])), CancellationToken.None);

        DiffChangeEntry entry = Assert.Single(DiffChangeListParser.Parse(result.Stdout.Span));
        Assert.Equal((FullBlobIdLength, FullBlobIdLength), (entry.OldBlob.Length, entry.NewBlob.Length));
    }

    [Fact]
    public async Task A_file_that_became_a_symlink_shows_as_one_type_change_with_both_halves()
    {
        repo.CommitFile("t", "plain\n", "base");
        GitResult hashed = repo.TryGitWithInput(repo.Path, Encoding.UTF8.GetBytes("target"), "hash-object", "-w", "--stdin");
        repo.Git("update-index", "--cacheinfo", $"120000,{hashed.StdoutText.Trim()},t");

        DiffFile file = await FileAsync(new DiffTarget.IndexVsHead(), "t");
        IReadOnlyList<DiffFileChange> changes = await service.GetChangesAsync(await OpenAsync(), new DiffTarget.IndexVsHead(), CancellationToken.None);

        Assert.Equal(DiffFileChangeStatus.TypeChanged, file.Status);
        Assert.Equal(("100644", "120000"), (file.OldMode, file.NewMode));
        Assert.Contains(file.Hunks.SelectMany(h => h.Lines), l => l is { Kind: DiffLineKind.Removed, Text: "plain" });
        Assert.Contains(file.Hunks.SelectMany(h => h.Lines), l => l is { Kind: DiffLineKind.Added, Text: "target" });
        Assert.Equal(DiffFileChangeStatus.TypeChanged, Assert.Single(changes).Status);
    }

    [Fact]
    public async Task A_blob_with_a_working_tree_encoding_is_read_as_the_repository_stores_it()
    {
        repo.Write(".gitattributes", "*.rc text working-tree-encoding=UTF-16LE\n");
        File.WriteAllBytes(System.IO.Path.Combine(repo.Path, "res.rc"), Encoding.Unicode.GetBytes("héllo\nsecond\n"));
        repo.Commit("encoded");

        byte[] blob = await service.GetBlobAsync(await OpenAsync(), "HEAD", "res.rc", CancellationToken.None);

        Assert.Equal("héllo\nsecond\n", Encoding.UTF8.GetString(blob));
    }

    [Fact]
    public async Task An_lfs_file_over_the_limit_is_never_read_into_memory_and_reports_its_sizes()
    {
        SetUpLfs();
        string big = new('x', BigFileMegabytes * 1024 * 1024);
        repo.CommitFile("big.lfstxt", big, "v1");
        GitObjectId second = repo.CommitFile("big.lfstxt", big + "more\n", "v2");

        DiffFile file = await FileAsync(new DiffTarget.CommitVsFirstParent(second), "big.lfstxt");

        Assert.True(file.IsLfsPointer);
        Assert.True(file.IsBinary);
        Assert.Equal(((long)big.Length, (long)big.Length + 5), (file.OldSize, file.NewSize));
        Assert.Empty(file.Hunks);
        Assert.DoesNotContain(context.Log.Entries, entry => entry.Args.Contains("--filters"));
    }

    [Fact]
    public async Task An_lfs_file_under_the_limit_still_diffs_by_its_real_lines_with_the_sizes_from_the_pointers()
    {
        SetUpLfs();
        repo.CommitFile("doc.lfstxt", "one\ntwo\n", "v1");
        GitObjectId second = repo.CommitFile("doc.lfstxt", "one\nTWO\n", "v2");

        DiffFile file = await FileAsync(new DiffTarget.CommitVsFirstParent(second), "doc.lfstxt");

        Assert.Equal((8L, 8L), (file.OldSize, file.NewSize));
        Assert.Contains(file.Hunks.SelectMany(h => h.Lines), l => l is { Kind: DiffLineKind.Added, Text: "TWO" });
    }

    [Fact]
    public async Task An_lfs_object_that_is_not_on_this_machine_gives_the_missing_content_state_not_an_error()
    {
        SetUpLfs();
        repo.Git("config", "lfs.url", "http://127.0.0.1:1/");
        repo.CommitFile("doc.lfstxt", "one\ntwo\n", "v1");
        GitObjectId second = repo.CommitFile("doc.lfstxt", "one\nTWO\n", "v2");
        string objects = System.IO.Path.Combine(repo.Path, ".git", "lfs", "objects");
        Directory.Delete(objects, true);

        DiffFile file = await FileAsync(new DiffTarget.CommitVsFirstParent(second), "doc.lfstxt");

        Assert.True(file.IsLfsPointer);
        Assert.True(file.IsLfsContentMissing);
        Assert.Empty(file.Hunks);
    }

    [Fact]
    public async Task A_diff_against_the_working_tree_queues_behind_writes_and_a_commit_diff_stays_a_plain_read()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "one");
        GitObjectId second = repo.CommitFile("a.txt", "2\n", "two");
        repo.Write("a.txt", "3\n");
        RepoContext open = await OpenAsync();

        await service.GetChangesAsync(open, new DiffTarget.WorkingTreeVsIndex(), CancellationToken.None);
        await service.GetFileDiffAsync(open, new DiffTarget.CommitVsWorkingTree(first.ToString()), "a.txt", DiffOptions.Standard, CancellationToken.None);
        await service.GetFileDiffAsync(open, new DiffTarget.CommitVsFirstParent(second), "a.txt", DiffOptions.Standard, CancellationToken.None);

        List<GitCommandLogEntry> diffs = context.Log.Entries.Where(e => e.Args.Contains("diff")).ToList();
        Assert.Equal(3, diffs.Count);
        Assert.Equal([GitAccess.ReadRefreshingIndex, GitAccess.ReadRefreshingIndex, GitAccess.Read], diffs.OrderBy(e => e.Id).Select(e => e.Access));
    }

    [Fact]
    public async Task A_commit_to_working_tree_diff_waits_for_a_running_write_and_never_overlaps_it()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "one");
        repo.Write("a.txt", "2\n");
        RepoContext open = await OpenAsync();
        IGitClient client = context.Clients.For(open);
        GitRequest nap = GitRequest.Write(repo.Path, "-c", "alias.nap=!sleep 2", "nap");

        Task write = client.RunAsync(nap, CancellationToken.None);
        await Task.Delay(300);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        IReadOnlyList<DiffFileChange> changes = await service.GetChangesAsync(open, new DiffTarget.CommitVsWorkingTree(first.ToString()), CancellationToken.None);
        TimeSpan waited = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        await write;

        Assert.Equal("a.txt", Assert.Single(changes).Path);
        Assert.True(waited > TimeSpan.FromSeconds(1), $"The diff ran beside the write after only {waited.TotalMilliseconds:F0} ms.");
        GitCommandLogEntry napEntry = Assert.Single(context.Log.Entries, e => e.Args.Contains("nap"));
        GitCommandLogEntry diffEntry = context.Log.Entries.First(e => e.Args.Contains("diff"));
        Assert.True(diffEntry.StartedAt >= napEntry.StartedAt + napEntry.Duration - TimeSpan.FromMilliseconds(100));
        Assert.DoesNotContain(context.Log.Entries, e => e.Stderr.Contains("index.lock", StringComparison.Ordinal));
    }
}
