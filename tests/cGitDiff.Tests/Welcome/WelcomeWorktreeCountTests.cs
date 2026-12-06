using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Tests.Support;
using cGitDiff.Welcome;

namespace cGitDiff.Tests.Welcome;

/// <summary>Each recent repository shows its worktree count once one background git call answers; a missing or unreadable folder shows none.</summary>
public sealed class WelcomeWorktreeCountTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task ARealRepository_CountsItsMainWorktreeAndEveryLinkedOne()
    {
        using var repo = TempRepo.Init();
        repo.CommitEmpty("one");
        var counter = new WelcomeWorktreeCounter(GitTestContext.Shared.Clients);

        Assert.Equal(1, await counter.CountAsync(repo.Path));

        repo.Git("worktree", "add", Path.Combine(repo.Root, "linked-a"), "-b", "side-a");
        repo.Git("worktree", "add", Path.Combine(repo.Root, "linked-b"), "-b", "side-b");
        var fresh = new WelcomeWorktreeCounter(GitTestContext.Shared.Clients);

        Assert.Equal(3, await fresh.CountAsync(repo.Path));
    }

    [Fact]
    public async Task TheAnswer_IsRememberedForTheSession_SoGitIsAskedOnce()
    {
        using var repo = TempRepo.Init();
        repo.CommitEmpty("one");
        var counter = new WelcomeWorktreeCounter(GitTestContext.Shared.Clients);
        Assert.Equal(1, await counter.CountAsync(repo.Path));

        repo.Git("worktree", "add", Path.Combine(repo.Root, "linked"), "-b", "side");

        Assert.Equal(1, await counter.CountAsync(repo.Path));
    }

    [Fact]
    public async Task AFolderThatIsGone_OrNotARepository_HasNoCount_AndThrowsNothing()
    {
        using var folder = new TempFolder();
        var counter = new WelcomeWorktreeCounter(GitTestContext.Shared.Clients);

        Assert.Null(await counter.CountAsync(Path.Combine(folder.Path, "gone")));
        Assert.Null(await counter.CountAsync(folder.Path));
    }

    [Fact]
    public async Task TheCountsArriveAfterThePageExists_AndOneUnreadableRepositoryLeavesTheOthersAlone()
    {
        using var repo = TempRepo.Init();
        repo.CommitEmpty("one");
        repo.Git("worktree", "add", Path.Combine(repo.Root, "linked"), "-b", "side");
        using var folder = new TempFolder();
        host.Settings.Store.Update<ShellSettings>(settings => settings
            .WithRecent(Path.Combine(folder.Path, "gone"), host.Time.Now.AddHours(-1))
            .WithRecent(repo.Path, host.Time.Now.AddHours(-2)));
        var commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, null!, host.GitClient, null!, host.Toasts);

        var viewModel = new WelcomeViewModel(host.Settings.Store, commands, host.Windows, host.Workspace, host.Time, new WelcomeWorktreeCounter(GitTestContext.Shared.Clients));

        Assert.All(viewModel.Recent, item => Assert.False(item.HasWorktrees));
        await WaitForAsync(() => viewModel.Recent.Any(item => item.HasWorktrees));
        Assert.Equal("2 worktrees", viewModel.Recent.Single(item => item.Path == repo.Path).WorktreesText);
        Assert.Equal(string.Empty, viewModel.Recent.Single(item => item.Path != repo.Path).WorktreesText);
    }

    [Fact]
    public void OneWorktree_IsSingular()
    {
        var item = new WelcomeRecentItem("app", @"C:\work\app", "now") { WorktreeCount = 1 };

        Assert.Equal("1 worktree", item.WorktreesText);
        Assert.Equal(string.Empty, new WelcomeRecentItem("app", @"C:\work\app", "now").WorktreesText);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = TempDirectory.Create("welcome-count");
        }

        public string Path { get; }

        public void Dispose()
        {
            TempDirectory.Delete(Path);
        }
    }
}
