using System.Text;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Blame;

/// <summary>Blame of files whose working tree encoding differs from what git stores, driven against real git.</summary>
public sealed class BlameEncodingTests : IDisposable
{
    private const string Attributes = "*.rc text working-tree-encoding=UTF-16LE\n";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public void Dispose()
    {
        repo.Dispose();
    }

    private GitObjectId CommitUtf16File(string path, string text)
    {
        repo.CommitFile(".gitattributes", Attributes, "attributes");
        File.WriteAllBytes(Path.Combine(repo.Path, path), new UnicodeEncoding(false, false).GetBytes(text));
        return repo.Commit("add " + path);
    }

    [Fact]
    public async Task A_committed_UTF16_file_reads_as_text_at_a_revision()
    {
        CommitUtf16File("app.rc", "first\nsecond\n");
        RepoContext context = await kit.OpenAsync(repo);

        BlameText text = await kit.Blame.ReadTextAsync(context, "HEAD", "app.rc", CancellationToken.None);

        Assert.False(text.IsBinary);
        Assert.Equal(("first\nsecond\n", 2), (text.Text.Replace("\r\n", "\n", StringComparison.Ordinal), text.LineCount));
    }

    [Fact]
    public async Task The_working_copy_of_a_UTF16_file_reads_as_text()
    {
        CommitUtf16File("app.rc", "first\nsecond\n");
        File.WriteAllBytes(Path.Combine(repo.Path, "app.rc"), new UnicodeEncoding(false, false).GetBytes("first\nsecond\nthird\n"));
        RepoContext context = await kit.OpenAsync(repo);

        BlameText text = await kit.Blame.ReadTextAsync(context, null, "app.rc", CancellationToken.None);

        Assert.False(text.IsBinary);
        Assert.Equal(3, text.LineCount);
    }

    [Fact]
    public async Task The_lines_of_a_UTF16_file_are_annotated_to_match_its_text()
    {
        GitObjectId commit = CommitUtf16File("app.rc", "first\nsecond\n");
        RepoContext context = await kit.OpenAsync(repo);
        BlameText text = await kit.Blame.ReadTextAsync(context, "HEAD", "app.rc", CancellationToken.None);

        List<BlameChunk> chunks = await kit.BlameAsync(repo, "app.rc", "HEAD", BlameOptions.Standard);

        var map = new BlameLineMap(text.LineCount);
        map.Apply(chunks);
        Assert.True(map.IsComplete);
        Assert.Equal(commit, map.CommitAt(2)!.Id);
    }

    [Fact]
    public async Task A_file_that_is_binary_without_any_encoding_attribute_stays_binary()
    {
        File.WriteAllBytes(Path.Combine(repo.Path, "b.dat"), [1, 0, 2, 0, 3]);
        repo.Commit("binary");
        RepoContext context = await kit.OpenAsync(repo);

        BlameText text = await kit.Blame.ReadTextAsync(context, "HEAD", "b.dat", CancellationToken.None);

        Assert.True(text.IsBinary);
    }

    [Fact]
    public async Task A_lone_carriage_return_in_a_committed_file_does_not_shift_the_rows_below_it()
    {
        repo.CommitFile("cr.txt", "a\rb\nc\n", "carriage return");
        RepoContext context = await kit.OpenAsync(repo);

        BlameText text = await kit.Blame.ReadTextAsync(context, "HEAD", "cr.txt", CancellationToken.None);

        Assert.Equal(2, text.LineCount);
        Assert.Equal(3, new ICSharpCode.AvalonEdit.Document.TextDocument(text.Text).LineCount);
    }
}
