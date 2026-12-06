using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Diff;

/// <summary>A stash keeps its untracked files in the third parent, so their diff and their content must be read from there.</summary>
public sealed class DiffStashUntrackedTests : IDisposable
{
    private const string UntrackedPath = "notes/todo.txt";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffService service = DiffTestKit.CreateService();
    private readonly DiffContentReader contents = DiffTestKit.CreateContentReader();

    public void Dispose()
    {
        repo.Dispose();
    }

    private GitObjectId StashWithUntracked()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.Write("a.txt", "changed\n");
        repo.Write(UntrackedPath, "first\nsecond\n");
        repo.Git("stash", "push", "--include-untracked", "-m", "work");
        return GitObjectId.Parse(repo.Git("rev-parse", "stash@{0}"));
    }

    private async Task<DiffFile> FileAsync(GitObjectId stash, string path)
    {
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        return await service.GetFileDiffAsync(context, new DiffTarget.StashCommit(stash), path, DiffOptions.Standard, CancellationToken.None);
    }

    [Fact]
    public async Task An_untracked_file_of_a_stash_diffs_as_a_new_file_with_its_lines()
    {
        GitObjectId stash = StashWithUntracked();

        DiffFile file = await FileAsync(stash, UntrackedPath);

        Assert.Equal(DiffFileChangeStatus.Added, file.Status);
        DiffHunk hunk = Assert.Single(file.Hunks);
        Assert.Equal(["first", "second"], hunk.Lines.Select(line => line.Text));
        Assert.All(hunk.Lines, line => Assert.Equal(DiffLineKind.Added, line.Kind));
    }

    [Fact]
    public async Task A_tracked_file_of_the_same_stash_still_diffs_against_the_commit_it_was_made_on()
    {
        GitObjectId stash = StashWithUntracked();

        DiffFile file = await FileAsync(stash, "a.txt");

        Assert.Equal(["base", "changed"], file.Hunks.Single().Lines.Select(line => line.Text));
    }

    [Fact]
    public async Task The_index_based_stash_target_diffs_an_untracked_file_the_same_way()
    {
        StashWithUntracked();
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        var target = new DiffTarget.StashChanges(0);

        DiffFile untracked = await service.GetFileDiffAsync(context, target, UntrackedPath, DiffOptions.Standard, CancellationToken.None);
        DiffFile tracked = await service.GetFileDiffAsync(context, target, "a.txt", DiffOptions.Standard, CancellationToken.None);
        byte[] bytes = await contents.ReadSideAsync(context, target, DiffSide.New, UntrackedPath, CancellationToken.None);

        Assert.Equal(["first", "second"], untracked.Hunks.Single().Lines.Select(line => line.Text));
        Assert.Equal(["base", "changed"], tracked.Hunks.Single().Lines.Select(line => line.Text));
        Assert.Equal("first\nsecond\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task A_stash_without_untracked_files_diffs_as_before()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.Write("a.txt", "changed\n");
        repo.Git("stash", "push", "-m", "work");
        GitObjectId stash = GitObjectId.Parse(repo.Git("rev-parse", "stash@{0}"));

        DiffFile file = await FileAsync(stash, "a.txt");

        Assert.Equal(["base", "changed"], file.Hunks.Single().Lines.Select(line => line.Text));
    }

    [Fact]
    public async Task The_new_side_of_an_untracked_stash_file_reads_the_stored_content()
    {
        GitObjectId stash = StashWithUntracked();
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        byte[] bytes = await contents.ReadSideAsync(context, new DiffTarget.StashCommit(stash), DiffSide.New, UntrackedPath, CancellationToken.None);

        Assert.Equal("first\nsecond\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Every_file_the_stash_lists_has_a_diff_with_lines_including_the_untracked_one()
    {
        GitObjectId stash = StashWithUntracked();
        var ops = OpsTestServices.Create();
        RepoContext context = await ops.OpenAsync(repo);

        IReadOnlyList<DiffFileChange> files = await ops.Stashes.GetFilesAsync(context, stash, CancellationToken.None);

        Assert.Equal(["a.txt", UntrackedPath], files.Select(file => file.Path).Order());
        foreach (DiffFileChange file in files)
        {
            DiffFile diff = await service.GetFileDiffAsync(context, new DiffTarget.StashCommit(stash), file.Path, file.OldPath, DiffOptions.Standard, CancellationToken.None);
            Assert.NotEmpty(diff.Hunks);
        }
    }

    [Fact]
    public void The_untracked_stash_target_compares_the_empty_tree_with_the_third_parent()
    {
        GitObjectId stash = GitObjectId.Parse(new string('a', GitObjectId.Sha1HexLength));
        var target = new DiffTarget.StashUntracked(stash);

        IReadOnlyList<string> arguments = DiffTargetRevisions.ToArguments(target, false);

        Assert.Equal($"{stash}^3", arguments[1]);
        Assert.Equal(arguments[0], DiffTargetRevisions.SideRevision(target, DiffSide.Old));
        Assert.Equal(arguments[1], DiffTargetRevisions.SideRevision(target, DiffSide.New));
    }
}
