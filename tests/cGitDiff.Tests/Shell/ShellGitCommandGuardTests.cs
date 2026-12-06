using cGitDiff.AppModes;
using cGitDiff.Safety;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

public sealed class ShellGitCommandGuardTests
{
    [Theory]
    [InlineData("reset --hard", SafetyAction.HardReset)]
    [InlineData("reset --hard HEAD~3", SafetyAction.HardReset)]
    [InlineData("-c core.editor=true reset --hard", SafetyAction.HardReset)]
    [InlineData("clean -fdx", SafetyAction.Clean)]
    [InlineData("clean -f", SafetyAction.Clean)]
    [InlineData("push --force-with-lease origin main", SafetyAction.ForcePush)]
    [InlineData("push --force-with-lease=main:abc origin main", SafetyAction.ForcePush)]
    [InlineData("push origin --delete topic", SafetyAction.DeleteBranch)]
    [InlineData("push origin :topic", SafetyAction.DeleteBranch)]
    [InlineData("branch -D old", SafetyAction.DeleteBranch)]
    [InlineData("branch -d -f old", SafetyAction.DeleteBranch)]
    [InlineData("branch --delete --force old", SafetyAction.DeleteBranch)]
    [InlineData("stash drop", SafetyAction.DropStash)]
    [InlineData("stash drop stash@{2}", SafetyAction.DropStash)]
    [InlineData("stash clear", SafetyAction.DropStash)]
    [InlineData("checkout -- a.txt", SafetyAction.Discard)]
    [InlineData("checkout -f main", SafetyAction.Discard)]
    [InlineData("checkout .", SafetyAction.Discard)]
    [InlineData("switch --discard-changes main", SafetyAction.Discard)]
    [InlineData("restore a.txt", SafetyAction.Discard)]
    [InlineData("restore --staged --worktree a.txt", SafetyAction.Discard)]
    public void DestructiveCommands_AreSortedByTheirSafetyAction(string command, SafetyAction expected)
    {
        var risk = ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse(command));

        Assert.Equal(expected, risk.Destructive);
        Assert.Null(risk.Rejection);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("log --oneline -n 5")]
    [InlineData("clean -n")]
    [InlineData("clean -nfd")]
    [InlineData("clean --dry-run -fd")]
    [InlineData("branch -d merged")]
    [InlineData("branch new-topic")]
    [InlineData("stash list")]
    [InlineData("stash")]
    [InlineData("checkout main")]
    [InlineData("switch main")]
    [InlineData("restore --staged a.txt")]
    [InlineData("reset --soft HEAD~1")]
    [InlineData("push origin topic")]
    [InlineData("push")]
    [InlineData("-C elsewhere status")]
    [InlineData("")]
    public void OrdinaryCommands_AskNothingDestructive(string command)
    {
        var risk = ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse(command));

        Assert.Null(risk.Destructive);
        Assert.Null(risk.Rejection);
    }

    [Theory]
    [InlineData("push --force")]
    [InlineData("push -f origin main")]
    [InlineData("push -fu origin main")]
    [InlineData("push origin +main")]
    [InlineData("push origin +refs/heads/main:refs/heads/main")]
    public void APlainForcePush_IsRefused(string command)
    {
        var risk = ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse(command));

        Assert.Contains("--force-with-lease", risk.Rejection);
    }

    [Theory]
    [InlineData("commit -m x", "commit")]
    [InlineData("commit --amend", "commit")]
    [InlineData("reset --soft HEAD~1", "reset")]
    [InlineData("reset --hard", "reset")]
    [InlineData("push --force-with-lease origin main", "force push")]
    public void CommitResetAndForcePush_AskAboutProtectedBranches(string command, string action)
    {
        Assert.Equal(action, ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse(command)).ProtectedAction);
    }

    [Fact]
    public void APush_NamesTheBranchesItWritesTo()
    {
        var risk = ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse("push --force-with-lease origin topic:release-1 refs/heads/main"));

        Assert.Equal(["release-1", "main"], risk.PushTargets);
    }

    [Theory]
    [InlineData("commit -m x", true)]
    [InlineData("reset --soft HEAD", true)]
    [InlineData("checkout main", true)]
    [InlineData("merge topic", true)]
    [InlineData("pull", true)]
    [InlineData("push", true)]
    [InlineData("stash push", true)]
    [InlineData("branch new", true)]
    [InlineData("tag v1", true)]
    [InlineData("worktree add ../w", true)]
    [InlineData("status", false)]
    [InlineData("log", false)]
    [InlineData("diff", false)]
    [InlineData("stash list", false)]
    [InlineData("branch -a", false)]
    [InlineData("branch --list feat*", false)]
    [InlineData("tag -l", false)]
    [InlineData("tag", false)]
    [InlineData("worktree list", false)]
    [InlineData("bisect good", false)]
    [InlineData("clean -n", false)]
    public void TheCommandsThatChangeTheRepository_AreTheOnesBisectModeBlocks(string command, bool mutates)
    {
        Assert.Equal(mutates, ShellGitCommandGuard.Assess(ShellGitCommandLine.Parse(command)).Mutates);
    }
}

public sealed class ShellGitLogSafetyTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public ShellGitLogSafetyTests()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
    }

    public void Dispose()
    {
        host.Dispose();
    }

    private async Task RunAsync(string command)
    {
        host.GitLog.CommandText = command;
        await host.GitLog.RunCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task AHardReset_OnAProtectedBranch_AsksBothQuestions_AndRunsNothingWhenDeclined()
    {
        host.Dialogs.DangerResult = false;

        await RunAsync("reset --hard HEAD~1");

        Assert.Contains("main", Assert.Single(host.Dialogs.Confirms).Message);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Empty(host.GitClient.Requests);
    }

    [Fact]
    public async Task AHardReset_OnAnOrdinaryBranch_AsksTheDangerQuestion_AndRunsWhenConfirmed()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 0, 0));

        await RunAsync("reset --hard HEAD~1");

        Assert.Empty(host.Dialogs.Confirms);
        var danger = Assert.Single(host.Dialogs.Dangers);
        Assert.Equal(["git reset --hard HEAD~1"], danger.Items);
        Assert.Equal(["reset", "--hard", "HEAD~1"], Assert.Single(host.GitClient.Requests).Args);
    }

    [Fact]
    public async Task ACommitOnAProtectedBranch_AsksFirst()
    {
        host.Dialogs.ConfirmResult = false;

        await RunAsync("commit -m x");

        Assert.Single(host.Dialogs.Confirms);
        Assert.Empty(host.GitClient.Requests);
    }

    [Fact]
    public async Task APushOfAProtectedBranchWithTheLease_AsksBothQuestionsNamingThatBranch()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 0, 0));

        await RunAsync("push --force-with-lease origin release-1");

        Assert.Contains("release-1", Assert.Single(host.Dialogs.Confirms).Message);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Single(host.GitClient.Requests);
    }

    [Fact]
    public async Task APlainForcePush_IsRefusedWithAnExplanation()
    {
        await RunAsync("push --force origin main");

        Assert.Empty(host.GitClient.Requests);
        Assert.Contains("--force-with-lease", Assert.Single(host.Toasts.Toasts).Text);
        Assert.Empty(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task CleanAndStashDrop_AskTheirQuestions_WhileADryRunAndStashListDoNot()
    {
        host.Dialogs.DangerResult = false;

        await RunAsync("clean -fdx");
        await RunAsync("stash drop");
        Assert.Equal(2, host.Dialogs.Dangers.Count);
        Assert.Empty(host.GitClient.Requests);

        await RunAsync("clean -n");
        await RunAsync("stash list");
        Assert.Equal(2, host.Dialogs.Dangers.Count);
        Assert.Equal(2, host.GitClient.Requests.Count);
    }

    [Fact]
    public async Task TheDangerToggles_AreHonoured_ButAHardResetAlwaysAsks()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 0, 0));
        host.Settings.Store.Update<SafetySettings>(current => current with { ConfirmClean = false });

        await RunAsync("clean -fd");
        Assert.Empty(host.Dialogs.Dangers);

        await RunAsync("reset --hard");
        Assert.Single(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task WhileBisecting_CommandsThatChangeTheRepositoryAreNotRun_ButReadingAndBisectAre()
    {
        host.Gate.SetMode(AppMode.Bisect);

        await RunAsync("commit -m x");
        Assert.Empty(host.GitClient.Requests);
        Assert.Equal(AppModeGate.BisectDisabledReason, Assert.Single(host.Toasts.Toasts).Text);

        await RunAsync("status");
        await RunAsync("bisect good");

        Assert.Equal(["status", "bisect"], host.GitClient.Requests.Select(request => request.Args[0]));
    }

    [Fact]
    public async Task ClosingTheWindowWhileACommandRuns_EndsQuietly()
    {
        host.GitClient.BlockUntilCancelled = true;
        host.GitLog.CommandText = "fetch";

        var running = host.GitLog.RunCommand.ExecuteAsync(null);
        host.GitLog.Dispose();

        await running;
        Assert.Empty(host.Toasts.Toasts);
    }
}
