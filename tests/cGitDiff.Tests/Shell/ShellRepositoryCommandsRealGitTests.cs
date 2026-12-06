using cGitDiff.Operations;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

/// <summary>Clone and Init run real git.exe in temp folders, so the argument lists are proven by their effect and not only by their text.</summary>
public sealed class ShellRepositoryCommandsRealGitTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly string folder = TempDirectory.Create("repository-real-git");
    private readonly ShellRepositoryCommands commands;

    public ShellRepositoryCommandsRealGitTests()
    {
        GitTestContext git = GitTestContext.Shared;
        var runner = new OperationRunner(host.Workspace, host.Dialogs, host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, runner, git.Clients, git.Locator, host.Toasts);
    }

    public void Dispose()
    {
        host.Dispose();
        TempDirectory.Delete(folder);
    }

    [Fact]
    public async Task Creating_a_repository_makes_a_real_one_on_main_and_opens_it()
    {
        string target = Path.Combine(folder, "fresh");
        host.Dialogs.OnCustom = request => ((ShellRepositoryDialogViewModel)request.Content).Folder = target;

        await commands.InitAsync();

        Assert.True(Directory.Exists(Path.Combine(target, ".git")));
        Assert.Equal("ref: refs/heads/main", (await File.ReadAllTextAsync(Path.Combine(target, ".git", "HEAD"))).Trim());
        Assert.Equal([target], host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task Cloning_a_local_repository_copies_its_commits_and_opens_the_clone()
    {
        using TempRepo source = TempRepo.Init();
        source.CommitFile("a.txt", "one" + Environment.NewLine, "first");
        string target = Path.Combine(folder, "copy");
        host.Dialogs.OnCustom = request =>
        {
            var model = (ShellRepositoryDialogViewModel)request.Content;
            model.Url = source.Path;
            model.Folder = target;
        };

        await commands.CloneAsync();

        Assert.True(File.Exists(Path.Combine(target, "a.txt")));
        Assert.True(Directory.Exists(Path.Combine(target, ".git")));
        Assert.Equal([target], host.Windows.FocusedPaths);
    }
}
