using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Safety;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

/// <summary>A command typed into the git log drawer runs real git.exe in the worktree and shows up in the log.</summary>
public sealed class ShellGitLogRealGitTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly string settingsFolder = TempDirectory.Create("git-log-real");
    private readonly SettingsHolder settings;

    public ShellGitLogRealGitTests()
    {
        settings = new SettingsHolder(settingsFolder);
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(settingsFolder);
        host.Dispose();
        repo.Dispose();
    }

    private ShellGitLogViewModel Drawer(GitTestContext git)
    {
        return new ShellGitLogViewModel(git.Log, new FakeUiDispatcher(), git.Clients, host.Workspace, host.Clipboard, host.Toasts, new SafetyGuard(settings.Store, host.Dialogs), host.Monitor, host.Gate);
    }

    [Fact]
    public async Task A_typed_command_runs_in_the_worktree_through_the_real_client_and_is_recorded_with_its_output()
    {
        repo.CommitFile("a.txt", "one" + Environment.NewLine, "first");
        GitTestContext git = GitTestContext.Shared;
        RepoContext context = await git.OpenAsync(repo.Path);
        host.Workspace.Focus(context);
        using ShellGitLogViewModel drawer = Drawer(git);
        drawer.CommandText = "rev-parse --is-inside-work-tree";

        await drawer.RunCommand.ExecuteAsync(null);

        GitCommandLogEntry entry = git.Log.Entries.Last(candidate => candidate.WorkingDirectory == repo.Path && candidate.Args.Contains("--is-inside-work-tree"));
        Assert.Equal(0, entry.ExitCode);
        Assert.Equal("true", entry.StdoutPreview.Trim());
        Assert.Equal(string.Empty, drawer.CommandText);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public async Task A_typed_command_that_git_refuses_keeps_its_text_and_tells_the_user_what_git_said()
    {
        GitTestContext git = GitTestContext.Shared;
        RepoContext context = await git.OpenAsync(repo.Path);
        host.Workspace.Focus(context);
        using ShellGitLogViewModel drawer = Drawer(git);
        drawer.CommandText = "nonsense-command";

        await drawer.RunCommand.ExecuteAsync(null);

        Assert.Equal("nonsense-command", drawer.CommandText);
        Assert.Contains("nonsense-command", Assert.Single(host.Toasts.Toasts).Text);
    }
}
