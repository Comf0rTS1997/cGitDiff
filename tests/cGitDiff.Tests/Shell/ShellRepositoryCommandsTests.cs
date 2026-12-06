using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Shell;

public sealed class ShellRepositoryCommandsTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly string folder = TempDirectory.Create("repository-commands");
    private readonly ShellRepositoryCommands commands;

    public ShellRepositoryCommandsTests()
    {
        var runner = new OperationRunner(host.Workspace, host.Dialogs, host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, runner, host.GitClient, new RepoLocator(host.GitClient), host.Toasts);
    }

    public void Dispose()
    {
        host.Dispose();
        TempDirectory.Delete(folder);
    }

    private void AnswerRevParse()
    {
        host.GitClient.Stdout = _ => $"{folder}\n{Path.Combine(folder, ".git")}\n{Path.Combine(folder, ".git")}\n";
    }

    [Fact]
    public async Task APickedRepositoryFolder_IsOpenedInThisWindow()
    {
        AnswerRevParse();
        host.Files.Folder = folder;

        await commands.PickAndOpenAsync();

        Assert.Equal([folder], host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task CancellingThePicker_DoesNothing()
    {
        host.Files.Folder = null;

        await commands.PickAndOpenAsync();

        Assert.Empty(host.Windows.FocusedPaths);
        Assert.Empty(host.GitClient.Requests);
    }

    [Fact]
    public async Task ADroppedFile_OpensTheFolderItIsIn()
    {
        AnswerRevParse();
        var file = Path.Combine(folder, "a.txt");
        await File.WriteAllTextAsync(file, "x");

        await commands.OpenPathAsync(file);

        Assert.Equal([folder], host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task ADropWhileBisecting_KeepsTheRepository_AndToastsWhy()
    {
        AnswerRevParse();
        host.Gate.SetMode(AppMode.Bisect);

        await commands.OpenDroppedAsync(folder, host.Gate);

        Assert.Empty(host.Windows.FocusedPaths);
        Assert.Empty(host.GitClient.Requests);
        var toast = Assert.Single(host.Toasts.Toasts);
        Assert.Equal(ToastKind.Warning, toast.Kind);
        Assert.Contains(AppModeGate.BisectDisabledReason, toast.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADropOutsideBisect_OpensTheFolder()
    {
        AnswerRevParse();

        await commands.OpenDroppedAsync(folder, host.Gate);

        Assert.Equal([folder], host.Windows.FocusedPaths);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public async Task AFolderThatIsNoRepository_OffersToInitializeIt()
    {
        host.GitClient.FailWith = new GitError(["rev-parse"], 128, "fatal: not a git repository (or any of the parent directories): .git");

        await commands.OpenPathAsync(folder);

        var offer = Assert.Single(host.Dialogs.Confirms);
        Assert.Equal("Initialize a repository here?", offer.Title);
        Assert.Contains(folder, offer.Message);
    }

    [Fact]
    public async Task AcceptingTheOffer_RunsGitInitOnMain_ThenOpensTheFolder()
    {
        host.GitClient.FailWith = new GitError(["rev-parse"], 128, "fatal: not a git repository");
        host.GitClient.FailWhen = request => request.Args[0] == "rev-parse";

        await commands.OpenPathAsync(folder);

        var init = host.GitClient.Requests.Single(request => request.Args[0] == "init");
        Assert.Equal(["init", "-b", "main"], init.Args);
        Assert.Equal(folder, init.WorkingDirectory);
        Assert.Equal([folder], host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task DecliningTheOffer_LeavesTheFolderAlone()
    {
        host.GitClient.FailWith = new GitError(["rev-parse"], 128, "fatal: not a git repository");
        host.Dialogs.ConfirmResult = false;

        await commands.OpenPathAsync(folder);

        Assert.Empty(host.Windows.FocusedPaths);
        Assert.Single(host.GitClient.Requests);
    }

    [Fact]
    public async Task AnyOtherGitFailureWhileLooking_IsShownNotSwallowed()
    {
        host.GitClient.FailWith = new GitError(["rev-parse"], -1, string.Empty, "Git for Windows was not found.");

        await commands.OpenPathAsync(folder);

        Assert.Equal("Git for Windows was not found.", Assert.Single(host.Dialogs.Errors).Message);
        Assert.Empty(host.Dialogs.Confirms);
    }

    [Fact]
    public async Task APathThatDoesNotExist_ToastsAnError()
    {
        await commands.OpenPathAsync(Path.Combine(folder, "missing", "deeper"));

        Assert.Single(host.Toasts.Toasts);
        Assert.Empty(host.GitClient.Requests);
    }

    [Fact]
    public async Task Clone_RunsGitCloneWithProgress_AndOpensTheNewFolder()
    {
        var target = Path.Combine(folder, "project");
        host.Dialogs.OnCustom = request =>
        {
            var model = Assert.IsType<ShellRepositoryDialogViewModel>(request.Content);
            model.Url = "https://example.com/team/project.git";
            model.Folder = target;
        };
        AnswerRevParse();

        await commands.CloneAsync();

        var clone = Assert.Single(host.GitClient.Requests);
        Assert.Equal(["clone", "--progress", "--", "https://example.com/team/project.git", target], clone.Args);
        Assert.Equal(GitAccess.Write, clone.Access);
        Assert.NotNull(clone.Progress);
        Assert.Equal(folder, clone.WorkingDirectory);
        Assert.Equal([target], host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task Clone_CanBeKilledByACancelBecauseItOnlyWritesTheNewFolder()
    {
        var target = Path.Combine(folder, "project");
        host.Dialogs.OnCustom = request =>
        {
            var model = Assert.IsType<ShellRepositoryDialogViewModel>(request.Content);
            model.Url = "https://example.com/team/project.git";
            model.Folder = target;
        };
        AnswerRevParse();

        await commands.CloneAsync();

        var clone = Assert.Single(host.GitClient.Requests);
        Assert.True(clone.CancelKillsWrite);
        Assert.True(clone.CancelKillsProcess);
    }

    [Fact]
    public async Task ACancelledCloneDialog_RunsNothing()
    {
        host.Dialogs.CustomResult = false;

        await commands.CloneAsync();

        Assert.Empty(host.GitClient.Requests);
    }

    [Fact]
    public async Task AFailedClone_ShowsTheGitError_AndOpensNothing()
    {
        host.Dialogs.OnCustom = request =>
        {
            var model = (ShellRepositoryDialogViewModel)request.Content;
            model.Url = "https://example.com/missing.git";
            model.Folder = Path.Combine(folder, "missing");
        };
        host.GitClient.FailWith = new GitError(["clone"], 128, "fatal: repository not found");

        await commands.CloneAsync();

        Assert.Contains("Clone", Assert.Single(host.Dialogs.Errors).Title);
        Assert.Empty(host.Windows.FocusedPaths);
    }

    [Fact]
    public async Task Create_RunsGitInitOnMainInTheFolder_AndOpensIt()
    {
        var target = Path.Combine(folder, "fresh");
        host.Dialogs.OnCustom = request => ((ShellRepositoryDialogViewModel)request.Content).Folder = target;
        AnswerRevParse();

        await commands.InitAsync();

        var init = Assert.Single(host.GitClient.Requests);
        Assert.Equal(["init", "-b", "main"], init.Args);
        Assert.Equal(target, init.WorkingDirectory);
        Assert.True(Directory.Exists(target));
        Assert.Equal([target], host.Windows.FocusedPaths);
    }
}

public sealed class ShellRepositoryDialogViewModelTests
{
    [Theory]
    [InlineData("https://host/team/project.git", "project")]
    [InlineData("git@host:team/project.git", "project")]
    [InlineData("https://host/team/project/", "project")]
    [InlineData("C:\\src\\local-repo", "local-repo")]
    [InlineData("project", "project")]
    public void NameFromUrl_IsTheLastSegmentWithoutDotGit(string url, string expected)
    {
        Assert.Equal(expected, ShellRepositoryDialogViewModel.NameFromUrl(url));
    }

    [Fact]
    public void Clone_NeedsAUrlAndAFolder_Create_NeedsAFolder()
    {
        var clone = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Clone, new FakeFileDialogs());
        var create = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Init, new FakeFileDialogs());

        clone.Folder = @"C:\x";
        create.Folder = @"C:\x";

        Assert.False(clone.CanConfirm);
        Assert.True(create.CanConfirm);

        clone.Url = "https://host/a.git";

        Assert.True(clone.CanConfirm);
    }

    [Fact]
    public void Browse_PutsTheRepositoryNameUnderTheChosenFolder_ForAClone()
    {
        var files = new FakeFileDialogs { Folder = @"C:\src" };
        var clone = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Clone, files) { Url = "https://host/team/tool.git" };

        clone.BrowseCommand.Execute(null);

        Assert.Equal(@"C:\src\tool", clone.Folder);
    }
}
