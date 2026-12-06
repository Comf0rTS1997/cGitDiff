namespace cGitDiff.Tests.Git;

public sealed class GitErrorTests
{
    [Fact]
    public void Message_is_the_first_meaningful_stderr_line_without_its_prefix()
    {
        var error = new GitError(["checkout", "x"], 128, "hint: use -f\nwarning: odd\nfatal: pathspec 'x' did not match\nmore\n");

        Assert.Equal("pathspec 'x' did not match", error.Message);
        Assert.Equal(128, error.ExitCode);
        Assert.Equal(["checkout", "x"], error.Args);
    }

    [Fact]
    public void Message_falls_back_to_the_exit_code_when_stderr_is_blank()
    {
        var error = new GitError(["status"], 3, "\n  \n");

        Assert.Equal("git exited with code 3.", error.Message);
    }

    [Fact]
    public void Explicit_message_wins_over_stderr()
    {
        var error = new GitError(["rev-parse"], 128, "fatal: raw", "Plain words");

        Assert.Equal("Plain words", error.Message);
        Assert.Equal("fatal: raw", error.Stderr);
    }
}
