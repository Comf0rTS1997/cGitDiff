using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Shell;

namespace cGitDiff.Tests.App;

public sealed class ShellTitleTests
{
    private static readonly RepoContext Main = new(@"C:\src\app", @"C:\src\app\.git", @"C:\src\app\.git", true, "app");
    private static readonly RepoContext Linked = new(@"C:\src\app-fix", @"C:\src\app\.git\worktrees\app-fix", @"C:\src\app\.git", false, "app-fix");

    [Fact]
    public void WithoutARepository_TheTitleIsTheAppName()
    {
        Assert.Equal("cGitDiff", ShellTitle.Format(null, AppMode.Normal));
    }

    [Fact]
    public void TheMainWorktree_ShowsOnlyTheRepositoryName()
    {
        Assert.Equal("app — cGitDiff", ShellTitle.Format(Main, AppMode.Normal));
    }

    [Fact]
    public void ALinkedWorktree_ShowsRepositoryAndWorktreeFolder()
    {
        Assert.Equal("app · app-fix — cGitDiff", ShellTitle.Format(Linked, AppMode.Normal));
        Assert.Equal("app", ShellTitle.RepoName(Linked));
    }

    [Fact]
    public void InBisectMode_TheTitleNamesTheRepositoryAndTheMode()
    {
        Assert.Equal("app — Bisect Mode", ShellTitle.Format(Main, AppMode.Bisect));
        Assert.Equal("app — Bisect Mode", ShellTitle.Format(Linked, AppMode.Bisect));
    }
}