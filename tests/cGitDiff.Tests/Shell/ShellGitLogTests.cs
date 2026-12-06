using cGitDiff.Core.Repo;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

public sealed class ShellGitLogTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    private static GitCommandLogEntry Entry(string command, GitRunState state, string stdout, string stderr)
    {
        return new GitCommandLogEntry(0, DateTimeOffset.Now, @"C:\repo", command.Split(' '), GitAccess.Read, state == GitRunState.Failed ? 128 : 0, TimeSpan.FromMilliseconds(12), stdout, false, stderr, state);
    }

    [Fact]
    public void EveryCommandTheLogRecords_BecomesARow_WithItsOutcome()
    {
        host.Log.Add(Entry("status --short", GitRunState.Succeeded, " M a.txt", string.Empty));
        host.Log.Add(Entry("push", GitRunState.Failed, string.Empty, "fatal: no remote"));

        var rows = host.GitLog.Rows;

        Assert.Equal(["git status --short", "git push"], rows.Select(row => row.CommandLine));
        Assert.Equal(["✓", "✗"], rows.Select(row => row.Mark));
        Assert.Equal("exit 128 · 12 ms", rows[1].Summary);
        Assert.True(rows[1].HasStderr);
        Assert.True(rows[0].HasStdout);
        Assert.Equal("repo", rows[0].Folder);
    }

    [Fact]
    public void AFailure_ShowsTheRedDotWithItsCount_UntilTheDrawerOpens()
    {
        host.Log.Add(Entry("push", GitRunState.Failed, string.Empty, "fatal"));
        host.Log.Add(Entry("fetch", GitRunState.Failed, string.Empty, "fatal"));

        Assert.True(host.GitLog.HasFailures);
        Assert.Equal("Git log (Ctrl+`): 2 failed commands", host.GitLog.ToolTipText);

        host.GitLog.ToggleCommand.Execute(null);

        Assert.False(host.GitLog.HasFailures);
        Assert.True(host.GitLog.IsOpen);
        Assert.Equal("Git log (Ctrl+`)", host.GitLog.ToolTipText);
    }

    [Fact]
    public void AFailureWhileTheDrawerIsOpen_DoesNotLightTheDot()
    {
        host.GitLog.ToggleCommand.Execute(null);

        host.Log.Add(Entry("push", GitRunState.Failed, string.Empty, "fatal"));

        Assert.False(host.GitLog.HasFailures);
        Assert.Single(host.GitLog.Rows);
    }

    [Fact]
    public void Clear_EmptiesTheLogAndTheRows()
    {
        host.Log.Add(Entry("push", GitRunState.Failed, string.Empty, "fatal"));

        host.GitLog.ClearCommand.Execute(null);

        Assert.Empty(host.GitLog.Rows);
        Assert.Empty(host.Log.Entries);
        Assert.False(host.GitLog.HasFailures);
    }

    [Fact]
    public void CopyLine_PutsTheCommandOnTheClipboard()
    {
        host.Log.Add(Entry("log --oneline -n 3", GitRunState.Succeeded, string.Empty, string.Empty));

        host.GitLog.CopyLineCommand.Execute(host.GitLog.Rows[0]);

        Assert.Equal(["git log --oneline -n 3"], host.Clipboard.Copied);
    }

    [Fact]
    public async Task RunningACommand_GoesThroughTheGitClientAsAWrite_InTheWorktree_ThenRefreshes()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.GitLog.CommandText = "git status --short";

        await host.GitLog.RunCommand.ExecuteAsync(null);

        var request = Assert.Single(host.GitClient.Requests);
        Assert.Equal(["status", "--short"], request.Args);
        Assert.Equal(GitAccess.Write, request.Access);
        Assert.Equal(ShellSnapshots.Repo.WorktreeRoot, request.WorkingDirectory);
        Assert.Equal(string.Empty, host.GitLog.CommandText);
        Assert.Contains(RepoChangeFlags.All, host.Workspace.Refreshes);
    }

    [Fact]
    public async Task ARunThatFails_ToastsTheGitMessage_AndKeepsTheText()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.GitClient.FailWith = new GitError(["nonsense"], 1, "git: 'nonsense' is not a git command.");
        host.GitLog.CommandText = "nonsense";

        await host.GitLog.RunCommand.ExecuteAsync(null);

        Assert.Contains("nonsense", Assert.Single(host.Toasts.Toasts).Text);
        Assert.Equal("nonsense", host.GitLog.CommandText);
    }

    [Fact]
    public async Task RunningWithoutARepository_AsksToOpenOne()
    {
        host.GitLog.CommandText = "status";

        await host.GitLog.RunCommand.ExecuteAsync(null);

        Assert.Empty(host.GitClient.Requests);
        Assert.Contains("Open a repository", Assert.Single(host.Toasts.Toasts).Text);
    }

    [Fact]
    public void TheRunButton_NeedsSomeText()
    {
        Assert.False(host.GitLog.RunCommand.CanExecute(null));

        host.GitLog.CommandText = "  status ";

        Assert.True(host.GitLog.RunCommand.CanExecute(null));
    }
}

public sealed class ShellGitCommandLineTests
{
    [Theory]
    [InlineData("status", new[] { "status" })]
    [InlineData("git status --short", new[] { "status", "--short" })]
    [InlineData("  GIT   log   -n  3 ", new[] { "log", "-n", "3" })]
    [InlineData("commit -m \"two words\"", new[] { "commit", "-m", "two words" })]
    [InlineData("commit -m \"say \\\"hi\\\"\"", new[] { "commit", "-m", "say \"hi\"" })]
    [InlineData("config user.name \"\"", new[] { "config", "user.name", "" })]
    [InlineData("", new string[0])]
    [InlineData("git", new string[0])]
    public void Parse_SplitsLikeAShell(string text, string[] expected)
    {
        Assert.Equal(expected, ShellGitCommandLine.Parse(text));
    }
}

public sealed class ShellFormatTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(30, "just now")]
    [InlineData(60, "1 minute ago")]
    [InlineData(600, "10 minutes ago")]
    [InlineData(3600, "1 hour ago")]
    [InlineData(7200, "2 hours ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(86400 * 12, "12 days ago")]
    [InlineData(86400 * 65, "2 months ago")]
    [InlineData(86400 * 800, "2 years ago")]
    public void Age_ReadsLikeAPerson(int seconds, string expected)
    {
        Assert.Equal(expected, ShellFormat.Age(Now.AddSeconds(-seconds), Now));
    }

    [Fact]
    public void ShortId_IsSevenCharacters_AndEmptyForNone()
    {
        Assert.Equal("0123456", ShellFormat.ShortId(GitObjectId.Parse(ShellSnapshots.FirstId)));
        Assert.Equal(string.Empty, ShellFormat.ShortId(GitObjectId.Empty));
    }
}
