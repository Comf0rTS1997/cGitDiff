using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Uses the real git-lfs on the machine against a local object store; no network is involved.</summary>
public sealed class DiffLfsTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffService service = DiffTestKit.CreateService();

    public DiffLfsTests()
    {
        repo.Git("lfs", "install", "--local");
        repo.Write(".gitattributes", "*.lfstxt filter=lfs diff=lfs merge=lfs -text\n*.lfsbin filter=lfs diff=lfs merge=lfs -text\n");
        repo.Commit("attributes");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_committed_lfs_text_file_diffs_by_its_real_lines_never_the_pointer()
    {
        repo.CommitFile("doc.lfstxt", "one\ntwo\nthree\n", "v1");
        GitObjectId second = repo.CommitFile("doc.lfstxt", "one\nTWO\nthree\nfour\n", "v2");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        DiffFile file = await service.GetFileDiffAsync(context, new DiffTarget.CommitVsFirstParent(second), "doc.lfstxt", DiffOptions.Standard, CancellationToken.None);

        Assert.True(file.IsLfsPointer);
        Assert.False(file.IsLfsContentMissing);
        string[] texts = file.Hunks.SelectMany(h => h.Lines).Select(l => l.Text).ToArray();
        Assert.Contains("TWO", texts);
        Assert.Contains("four", texts);
        Assert.DoesNotContain(texts, t => t.StartsWith("oid sha256", StringComparison.Ordinal) || t.StartsWith("version https", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_uncommitted_edit_of_an_lfs_file_diffs_the_disk_against_the_index_content()
    {
        repo.CommitFile("doc.lfstxt", "one\ntwo\n", "v1");
        repo.Write("doc.lfstxt", "one\nTWO\n");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        DiffFile file = await service.GetFileDiffAsync(context, new DiffTarget.WorkingTreeVsIndex(), "doc.lfstxt", DiffOptions.Standard, CancellationToken.None);

        Assert.True(file.IsLfsPointer);
        Assert.Equal(["one", "two", "TWO"], file.Hunks.Single().Lines.Select(l => l.Text));
    }

    [Fact]
    public async Task An_lfs_binary_reports_the_real_sizes_and_no_text()
    {
        repo.CommitFile("blob.lfsbin", "ab\0cd", "v1");
        GitObjectId second = repo.CommitFile("blob.lfsbin", "abc\0defg", "v2");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        DiffFile file = await service.GetFileDiffAsync(context, new DiffTarget.CommitVsFirstParent(second), "blob.lfsbin", DiffOptions.Standard, CancellationToken.None);

        Assert.True(file.IsLfsPointer);
        Assert.True(file.IsBinary);
        Assert.Equal((5L, 8L), (file.OldSize, file.NewSize));
        Assert.Empty(file.Hunks);
    }

    [Fact]
    public async Task Reading_an_lfs_blob_gives_the_real_content()
    {
        GitObjectId first = repo.CommitFile("doc.lfstxt", "real content\n", "v1");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        byte[] blob = await service.GetBlobAsync(context, first.ToString(), "doc.lfstxt", CancellationToken.None);

        Assert.Equal("real content\n", Encoding.UTF8.GetString(blob));
    }

    [Fact]
    public async Task A_new_lfs_file_is_shown_as_all_added_lines()
    {
        GitObjectId added = repo.CommitFile("fresh.lfstxt", "a\nb\n", "add");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        DiffFile file = await service.GetFileDiffAsync(context, new DiffTarget.CommitVsFirstParent(added), "fresh.lfstxt", DiffOptions.Standard, CancellationToken.None);

        Assert.Equal(DiffFileChangeStatus.Added, file.Status);
        Assert.Equal(["a", "b"], file.Hunks.Single().Lines.Select(l => l.Text));
    }
}
