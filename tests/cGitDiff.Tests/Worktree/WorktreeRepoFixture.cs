using cGitDiff.Core.Repo;
using cGitDiff.Tests.Pickers;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Pickers;

/// <summary>A real repository with one linked worktree, plus the picker kit focused on its main worktree.</summary>
public sealed class WorktreeRepoFixture : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();

    public WorktreeRepoFixture()
    {
        repo.CommitFile("a.txt", "1", "init");
        repo.AddWorktree("wt", "feature", true);
        MainPath = Normalize(repo.Path);
        LinkedPath = Normalize(repo.WorktreePath("wt"));
        MissingPath = Normalize(repo.WorktreePath("gone"));
        Kit.WorktreeList.Worktrees.AddRange(
        [
            PickerData.Worktree(MainPath, "main", true),
            PickerData.Worktree(LinkedPath, "feature", false),
            PickerData.Worktree(MissingPath, "old", false, false, false),
        ]);
        Main = TestAsync.Run(GitTestContext.Shared.OpenAsync(MainPath));
        Linked = TestAsync.Run(GitTestContext.Shared.OpenAsync(LinkedPath));
    }

    public PickerTestKit Kit { get; } = new();

    public string MainPath { get; }

    public string LinkedPath { get; }

    public string MissingPath { get; }

    public RepoContext Main { get; }

    public RepoContext Linked { get; }

    public string GitDirOfLinked => Linked.GitDir;

    public void FocusMain()
    {
        Kit.Workspace.Focus(Main);
    }

    public void FocusLinked()
    {
        Kit.Workspace.Focus(Linked);
    }

    public void Dispose()
    {
        Kit.Dispose();
        repo.Dispose();
    }

    private static string Normalize(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
