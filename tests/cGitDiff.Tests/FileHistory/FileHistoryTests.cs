using System.Text;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Tests.Blame;

namespace cGitDiff.Tests.FileHistory;

public sealed class FileHistoryTests : IDisposable
{
    private const string FirstId = "1111111111111111111111111111111111111111";
    private const string SecondId = "2222222222222222222222222222222222222222";
    private const string ThirdId = "3333333333333333333333333333333333333333";
    private const char RecordStart = '\u001e';
    private const char FieldSeparator = '\u001f';

    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public void Dispose()
    {
        repo.Dispose();
    }

    private static string Header(string id, string subject)
    {
        return $"{RecordStart}{id}{FieldSeparator}{FieldSeparator}A{FieldSeparator}a@e.com{FieldSeparator}100{FieldSeparator}A{FieldSeparator}a@e.com{FieldSeparator}100{FieldSeparator}{subject}";
    }

    private static List<FileHistoryEntry> ParseTokens(string startPath, params string[] tokens)
    {
        var parser = new FileHistoryParser(new HistoryLogParser(new HistoryTextInterner()), startPath);
        var entries = new List<FileHistoryEntry>();

        foreach (string token in tokens)
        {
            if (parser.Push(Encoding.UTF8.GetBytes(token)) is { } entry)
            {
                entries.Add(entry);
            }
        }

        if (parser.Finish() is { } last)
        {
            entries.Add(last);
        }

        return entries;
    }

    [Fact]
    public void The_path_follows_a_rename_back_and_the_commit_before_it_has_the_old_name()
    {
        List<FileHistoryEntry> entries = ParseTokens(
            "b.txt",
            Header(ThirdId, "edit"), "\nM", "b.txt",
            Header(SecondId, "rename"), "\nR100", "a.txt", "b.txt",
            Header(FirstId, "add"), "\nA", "a.txt");

        Assert.Equal(["b.txt", "b.txt", "a.txt"], entries.Select(entry => entry.Path));
        Assert.Equal([null, "a.txt", null], entries.Select(entry => entry.OldPath));
        Assert.Equal([DiffFileChangeStatus.Modified, DiffFileChangeStatus.Renamed, DiffFileChangeStatus.Added], entries.Select(entry => entry.Status));
    }

    [Fact]
    public void A_commit_with_no_name_status_such_as_a_merge_keeps_the_path_of_its_neighbours()
    {
        List<FileHistoryEntry> entries = ParseTokens(
            "b.txt",
            Header(ThirdId, "merge"),
            Header(SecondId, "rename"), "\nR090", "a.txt", "b.txt",
            Header(FirstId, "merge before the rename"));

        Assert.Equal(["b.txt", "b.txt", "a.txt"], entries.Select(entry => entry.Path));
        Assert.Equal(DiffFileChangeStatus.Modified, entries[0].Status);
    }

    [Fact]
    public void A_directory_filter_that_lists_several_files_keeps_the_first_one()
    {
        List<FileHistoryEntry> entries = ParseTokens("dir", Header(FirstId, "two files"), "\nM", "dir/a.txt", "A", "dir/b.txt");

        FileHistoryEntry entry = Assert.Single(entries);
        Assert.Equal(("dir/a.txt", DiffFileChangeStatus.Modified), (entry.Path, entry.Status));
    }

    [Fact]
    public async Task The_history_goes_back_across_a_rename_with_the_path_of_each_commit()
    {
        GitObjectId add = repo.CommitFile("a.txt", "one\ntwo\nthree\nfour\n", "add");
        GitObjectId edit = repo.CommitFile("a.txt", "one\n2\nthree\nfour\n", "edit before rename");
        repo.Rename("a.txt", "b.txt");
        GitObjectId rename = repo.Commit("rename");
        GitObjectId after = repo.CommitFile("b.txt", "one\n2\nthree\n4\n", "edit after rename");
        repo.CommitFile("other.txt", "x\n", "unrelated");

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "b.txt", null);

        Assert.Equal([after, rename, edit, add], entries.Select(entry => entry.Header.Id));
        Assert.Equal(["b.txt", "b.txt", "a.txt", "a.txt"], entries.Select(entry => entry.Path));
        Assert.Equal("a.txt", entries[1].OldPath);
        Assert.Equal(DiffFileChangeStatus.Renamed, entries[1].Status);
        Assert.Equal(DiffFileChangeStatus.Added, entries[3].Status);
        Assert.Equal("edit after rename", entries[0].Header.Subject);
    }

    [Fact]
    public async Task The_history_can_start_at_an_older_revision()
    {
        GitObjectId add = repo.CommitFile("a.txt", "1\n", "add");
        GitObjectId edit = repo.CommitFile("a.txt", "2\n", "edit");
        repo.CommitFile("a.txt", "3\n", "edit again");

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "a.txt", edit.ToString());

        Assert.Equal([edit, add], entries.Select(entry => entry.Header.Id));
    }

    [Fact]
    public async Task A_file_without_history_gives_one_empty_last_batch()
    {
        repo.CommitFile("a.txt", "1\n", "add");

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "nothing.txt", null);

        Assert.Empty(entries);
    }

    [Fact]
    public async Task An_unknown_start_revision_is_reported_by_name()
    {
        repo.CommitFile("a.txt", "1\n", "add");

        await Assert.ThrowsAsync<BlameRevisionNotFoundException>(() => kit.HistoryAsync(repo, "a.txt", "nope"));
    }

    [Fact]
    public async Task The_diff_of_a_renamed_file_in_its_commit_comes_from_the_diff_service_with_both_paths()
    {
        repo.CommitFile("a.txt", "one\ntwo\nthree\nfour\nfive\nsix\n", "add");
        repo.Rename("a.txt", "b.txt");
        GitObjectId rename = repo.Commit("rename");
        var context = await kit.OpenAsync(repo);

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "b.txt", null);
        FileHistoryEntry entry = entries[0];
        DiffFile diff = await kit.Diffs.GetFileDiffAsync(context, new DiffTarget.CommitVsFirstParent(rename), entry.Path, entry.OldPath, DiffOptions.Standard, CancellationToken.None);

        Assert.Equal(("b.txt", "a.txt", DiffFileChangeStatus.Renamed), (diff.Path, diff.OldPath, diff.Status));
    }

    [Fact]
    public async Task A_file_name_with_glob_characters_is_matched_literally()
    {
        repo.CommitFile("a1.txt", "one", "add a1");
        GitObjectId bracket = repo.CommitFile("a[1].txt", "something else entirely", "add a[1]");
        repo.CommitFile("a1.txt", "two", "change a1");

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "a[1].txt", null);

        Assert.Equal([bracket], entries.Select(entry => entry.Header.Id));
    }
}
