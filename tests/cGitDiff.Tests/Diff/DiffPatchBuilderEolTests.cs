using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Line patches next to a "No newline at end of file" note must never join two lines; every case runs through the real `git apply`.</summary>
public sealed class DiffPatchBuilderEolTests : IDisposable
{
    private const string FileName = "f.txt";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffService service = DiffTestKit.CreateService();

    public void Dispose()
    {
        repo.Dispose();
    }

    private async Task<DiffFile> DiffAsync(DiffTarget target)
    {
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        return await service.GetFileDiffAsync(context, target, FileName, DiffOptions.Standard, CancellationToken.None);
    }

    private static int IndexOf(DiffFile file, DiffLineKind kind, string text)
    {
        return Array.FindIndex(file.Hunks[0].Lines, line => line.Kind == kind && line.Text == text);
    }

    private void ApplyOk(string patch, params string[] options)
    {
        GitResult result = DiffTestKit.Apply(repo, patch, options);
        Assert.True(result.ExitCode == 0, $"git apply {string.Join(' ', options)} failed: {result.Stderr}\n{patch}");
    }

    private string Index()
    {
        return repo.TryGit("show", ":" + FileName).StdoutText;
    }

    private string Disk()
    {
        return File.ReadAllText(System.IO.Path.Combine(repo.Path, FileName), new UTF8Encoding(false));
    }

    [Fact]
    public async Task Staging_only_the_new_last_line_after_a_line_without_a_final_newline_also_stages_that_lines_newline()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nb\nc\n");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Added, "c")), false), "--cached");

        Assert.Equal("a\nb\nc\n", Index());
    }

    [Fact]
    public async Task Staging_only_the_new_version_of_a_changed_last_line_takes_its_removal_with_it()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nB");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Added, "B")), false), "--cached");

        Assert.Equal("a\nB", Index());
    }

    [Fact]
    public async Task Staging_only_the_added_line_when_the_file_gains_a_final_newline_replaces_the_old_last_line()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nb\n");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Added, "b")), false), "--cached");

        Assert.Equal("a\nb\n", Index());
    }

    [Fact]
    public async Task Staging_only_the_removal_of_a_last_line_without_a_newline_keeps_the_note_and_the_result_is_valid()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nB");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Removed, "b")), false), "--cached");

        Assert.Equal("a\n", Index());
    }

    [Fact]
    public async Task Discarding_only_the_old_line_of_a_changed_last_line_restores_it_without_joining_the_new_one()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nB");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Removed, "b")), true), "-R");

        Assert.Equal("a\nb\nB", Disk());
    }

    [Fact]
    public async Task Discarding_only_the_new_last_line_removes_it_and_leaves_the_rest()
    {
        repo.CommitFile(FileName, "a\nb", "base");
        repo.Write(FileName, "a\nb\nc\n");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Added, "c")), true), "-R");

        Assert.Equal("a\nb\n", Disk());
    }

    [Fact]
    public async Task Unstaging_only_the_removed_line_of_a_changed_last_line_does_not_join_lines()
    {
        repo.CommitFile(FileName, "a\nb\n", "base");
        repo.Write(FileName, "a\nB");
        repo.Git("add", FileName);
        DiffFile file = await DiffAsync(new DiffTarget.IndexVsHead());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Removed, "b")), true), "--cached", "-R");

        Assert.Equal("a\nb\nB", Index());
    }

    [Fact]
    public async Task Unstaging_only_the_added_line_of_a_changed_last_line_leaves_the_old_line_staged_as_removed()
    {
        repo.CommitFile(FileName, "a\nb\n", "base");
        repo.Write(FileName, "a\nB");
        repo.Git("add", FileName);
        DiffFile file = await DiffAsync(new DiffTarget.IndexVsHead());

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(IndexOf(file, DiffLineKind.Added, "B")), true), "--cached", "-R");

        Assert.Equal("a\n", Index());
    }

    [Fact]
    public async Task A_file_that_loses_its_final_newline_can_be_staged_one_line_at_a_time_without_corruption()
    {
        repo.CommitFile(FileName, "a\nb\nc\nd\ne\nf\ng\n", "base");
        repo.Write(FileName, "a\nB\nc\nd\ne\nf\nG");
        DiffFile file = await DiffAsync(new DiffTarget.WorkingTreeVsIndex());

        int[] change = [IndexOf(file, DiffLineKind.Removed, "b"), IndexOf(file, DiffLineKind.Added, "B")];

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(change), false), "--cached");

        Assert.Equal("a\nB\nc\nd\ne\nf\ng\n", Index());
    }
}
