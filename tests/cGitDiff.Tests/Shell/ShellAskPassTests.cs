using cGitDiff.AppModes;
using cGitDiff.Shell;

namespace cGitDiff.Tests.Shell;

public sealed class ShellAskPassTests
{
    [Theory]
    [InlineData("Username for 'https://gitlab.com': ", false)]
    [InlineData("Password for 'https://ada@gitlab.com': ", true)]
    [InlineData("Enter passphrase for key '/c/Users/ada/.ssh/id_ed25519': ", true)]
    [InlineData("ada@host's password: ", true)]
    [InlineData("Are you sure you want to continue connecting (yes/no/[fingerprint])? ", false)]
    [InlineData("Password for 'https://ada@host': ", true)]
    [InlineData("alice@login.cluster.edu's password: ", true)]
    [InlineData("Enter passphrase for key '/home/login/.ssh/id_rsa': ", true)]
    [InlineData("Enter PIN for 'PIV Card Holder pin (PIV_II)': ", true)]
    [InlineData("Username for 'https://host/login/project.git': ", false)]
    [InlineData("something git has never asked before: ", true)]
    public void ThePromptDecidesWhetherTheAnswerIsHidden(string prompt, bool secret)
    {
        Assert.Equal(secret, ShellAskPassPrompt.IsSecret(prompt));
    }

    [Fact]
    public void TheModeIsTheAskPassSwitch_WithAParameterlessConstructor()
    {
        Assert.Equal("--askpass", new ShellAskPassMode().Switch);
    }

    [Fact]
    public void AnAnswer_IsPrintedWithANewline_AndExitsZero()
    {
        string? shownPrompt = null;
        bool? shownSecret = null;
        var mode = new ShellAskPassMode((prompt, secret) =>
        {
            shownPrompt = prompt;
            shownSecret = secret;
            return "hunter 2";
        });
        using var output = new MemoryStream();

        var exitCode = mode.Run(["Password for 'https://ada@host':"], output);

        Assert.Equal(0, exitCode);
        Assert.Equal("hunter 2\n", System.Text.Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal("Password for 'https://ada@host':", shownPrompt);
        Assert.True(shownSecret);
    }

    [Fact]
    public void ThePromptIsJoinedWhenGitSplitsItIntoWords()
    {
        string? shownPrompt = null;
        var mode = new ShellAskPassMode((prompt, _) =>
        {
            shownPrompt = prompt;
            return string.Empty;
        });
        using var output = new MemoryStream();

        mode.Run(["Username", "for", "'https://host':"], output);

        Assert.Equal("Username for 'https://host':", shownPrompt);
    }

    [Fact]
    public void CancellingExitsOneAndPrintsNothing()
    {
        var mode = new ShellAskPassMode((_, _) => null);
        using var output = new MemoryStream();

        var exitCode = mode.Run(["Password:"], output);

        Assert.Equal(ShellAskPassMode.CancelledExitCode, exitCode);
        Assert.Equal(1, exitCode);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void TheEnvironmentModeRoutesAGitPromptToTheHandler_WithoutASwitch()
    {
        var answered = new List<string>();
        var registry = new AppModeRegistry([new ShellAskPassMode((prompt, _) =>
        {
            answered.Add(prompt);
            return null;
        })]);

        Assert.True(registry.TryRun(["Username for 'https://host': "], "askpass", out var exitCode));

        Assert.Equal(ShellAskPassMode.CancelledExitCode, exitCode);
        Assert.Equal(["Username for 'https://host':"], answered.Select(prompt => prompt.Trim()));
    }
}
