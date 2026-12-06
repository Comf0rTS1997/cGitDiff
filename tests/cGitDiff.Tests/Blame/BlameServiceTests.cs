using cGitDiff.Core.Blame;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Blame;

/// <summary>Drives the real blame service against temp repositories with the isolated git configuration.</summary>
public sealed class BlameServiceTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public void Dispose()
    {
        repo.Dispose();
    }

    private static BlameLineMap MapOf(int lineCount, IEnumerable<BlameChunk> chunks)
    {
        var map = new BlameLineMap(lineCount);
        map.Apply([.. chunks]);
        return map;
    }

    [Fact]
    public async Task Each_line_is_attributed_to_the_commit_that_wrote_it()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\nb\nc\n", "first");
        GitObjectId second = repo.CommitFile("f.txt", "a\nB\nc\n", "second");

        BlameLineMap map = MapOf(3, await kit.BlameAsync(repo, "f.txt", "HEAD", BlameOptions.Standard));

        Assert.True(map.IsComplete);
        Assert.Equal([first, second, first], [map.CommitAt(1)!.Id, map.CommitAt(2)!.Id, map.CommitAt(3)!.Id]);
        Assert.Equal("second", map.CommitAt(2)!.Summary);
        Assert.True(map.CommitAt(1)!.IsBoundary);
    }

    [Fact]
    public async Task A_revision_hides_the_commits_after_it()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\nb\n", "first");
        repo.CommitFile("f.txt", "a\nB\n", "second");

        BlameLineMap map = MapOf(2, await kit.BlameAsync(repo, "f.txt", first.ToString(), BlameOptions.Standard));

        Assert.All(new[] { 1, 2 }, line => Assert.Equal(first, map.CommitAt(line)!.Id));
    }

    [Fact]
    public async Task A_null_revision_blames_the_working_copy_and_marks_lines_not_committed_yet()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\nb\n", "first");
        repo.Write("f.txt", "a\nb\nlocal\n");

        BlameLineMap map = MapOf(3, await kit.BlameAsync(repo, "f.txt", null, BlameOptions.Standard));

        Assert.Equal(first, map.CommitAt(1)!.Id);
        Assert.True(map.CommitAt(3)!.IsUncommitted);
    }

    [Fact]
    public async Task A_renamed_file_keeps_the_old_path_for_lines_from_before_the_rename()
    {
        GitObjectId first = repo.CommitFile("old.txt", "keep\nchange\n", "first");
        repo.Rename("old.txt", "new.txt");
        repo.Commit("rename");
        repo.CommitFile("new.txt", "keep\nchanged\n", "edit");

        List<BlameChunk> chunks = await kit.BlameAsync(repo, "new.txt", "HEAD", BlameOptions.Standard);

        BlameChunk kept = chunks.Single(chunk => chunk.FinalLine == 1);
        Assert.Equal((first, "old.txt"), (kept.Commit.Id, kept.FilePath));
        BlameChunk edited = chunks.Single(chunk => chunk.FinalLine == 2);
        Assert.Equal("new.txt", edited.FilePath);
        Assert.True(edited.HasPrevious);
    }

    [Fact]
    public async Task Blame_before_a_change_goes_to_the_previous_revision_and_path_the_chunk_reports()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\nb\n", "first");
        repo.CommitFile("f.txt", "a\nB\n", "second");

        List<BlameChunk> chunks = await kit.BlameAsync(repo, "f.txt", "HEAD", BlameOptions.Standard);
        BlameChunk changed = chunks.Single(chunk => chunk.FinalLine == 2);
        List<BlameChunk> before = await kit.BlameAsync(repo, changed.PreviousPath!, changed.PreviousId!.Value.ToString(), BlameOptions.Standard);

        Assert.Equal(first, changed.PreviousId);
        Assert.All(before, chunk => Assert.Equal(first, chunk.Commit.Id));
    }

    [Fact]
    public async Task Ignoring_whitespace_looks_past_a_reindent()
    {
        GitObjectId first = repo.CommitFile("f.txt", "x\ny\n", "first");
        GitObjectId reindent = repo.CommitFile("f.txt", "  x\n  y\n", "reindent");

        BlameLineMap plain = MapOf(2, await kit.BlameAsync(repo, "f.txt", "HEAD", BlameOptions.Standard));
        BlameLineMap ignoring = MapOf(2, await kit.BlameAsync(repo, "f.txt", "HEAD", new BlameOptions { IgnoreWhitespace = true }));

        Assert.Equal(reindent, plain.CommitAt(1)!.Id);
        Assert.Equal(first, ignoring.CommitAt(1)!.Id);
    }

    [Fact]
    public async Task The_ignore_revs_file_hides_a_formatting_commit_when_it_exists_and_the_option_is_on()
    {
        GitObjectId first = repo.CommitFile("f.txt", "alpha\nbeta\n", "first");
        GitObjectId format = repo.CommitFile("f.txt", "alpha \nbeta \n", "format");
        repo.CommitFile(".git-blame-ignore-revs", format + "\n", "ignore the format commit");

        BlameLineMap honoring = MapOf(2, await kit.BlameAsync(repo, "f.txt", "HEAD", BlameOptions.Standard));
        BlameLineMap ignoringTheFile = MapOf(2, await kit.BlameAsync(repo, "f.txt", "HEAD", new BlameOptions { HonorIgnoreRevsFile = false }));

        Assert.Equal(first, honoring.CommitAt(1)!.Id);
        Assert.Equal(format, ignoringTheFile.CommitAt(1)!.Id);
    }

    [Fact]
    public async Task A_revision_that_does_not_exist_is_reported_by_name()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        var error = await Assert.ThrowsAsync<BlameRevisionNotFoundException>(() => kit.BlameAsync(repo, "f.txt", "no-such-branch", BlameOptions.Standard));

        Assert.Equal("no-such-branch", error.Revision);
    }

    [Fact]
    public async Task A_path_that_is_not_in_the_revision_fails_with_the_git_message()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        var error = await Assert.ThrowsAsync<GitError>(() => kit.BlameAsync(repo, "missing.txt", "HEAD", BlameOptions.Standard));

        Assert.Contains("missing.txt", error.Message);
    }

    [Fact]
    public async Task The_text_comes_from_the_revision_or_from_disk()
    {
        GitObjectId first = repo.CommitFile("f.txt", "one\ntwo\n", "first");
        repo.CommitFile("f.txt", "one\ntwo\nthree\n", "second");
        repo.Write("f.txt", "one\ntwo\nthree\nfour");
        RepoContext context = await kit.OpenAsync(repo);

        BlameText old = await kit.Blame.ReadTextAsync(context, first.ToString(), "f.txt", CancellationToken.None);
        BlameText disk = await kit.Blame.ReadTextAsync(context, null, "f.txt", CancellationToken.None);

        Assert.Equal(("one\ntwo\n", 2), (old.Text, old.LineCount));
        Assert.Equal(4, disk.LineCount);
        Assert.False(disk.IsBinary);
    }

    [Fact]
    public async Task A_binary_file_has_no_text()
    {
        File.WriteAllBytes(Path.Combine(repo.Path, "b.bin"), [1, 2, 0, 3, 4]);
        repo.Commit("binary");
        RepoContext context = await kit.OpenAsync(repo);

        BlameText text = await kit.Blame.ReadTextAsync(context, "HEAD", "b.bin", CancellationToken.None);

        Assert.True(text.IsBinary);
        Assert.Equal(0, text.LineCount);
    }
}
