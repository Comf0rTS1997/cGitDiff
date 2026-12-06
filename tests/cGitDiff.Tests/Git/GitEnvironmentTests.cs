namespace cGitDiff.Tests.Git;

public sealed class GitEnvironmentTests
{
    [Theory]
    [InlineData("git version 2.55.0.windows.3", 2, 55, 0)]
    [InlineData("git version 2.40.1\n", 2, 40, 1)]
    public void ParseGitVersion_reads_major_minor_patch(string text, int major, int minor, int patch)
    {
        Version? version = GitEnvironment.ParseGitVersion(text);

        Assert.Equal(new Version(major, minor, patch), version);
    }

    [Fact]
    public void ParseGitVersion_returns_null_for_unrelated_text()
    {
        Assert.Null(GitEnvironment.ParseGitVersion("hello"));
    }

    [Fact]
    public void ParseLfsVersion_reads_the_version_after_the_slash()
    {
        Assert.Equal("3.7.1", GitEnvironment.ParseLfsVersion("git-lfs/3.7.1 (GitHub; windows amd64; go 1.25.0)"));
        Assert.Null(GitEnvironment.ParseLfsVersion("nope"));
    }

    [Fact]
    public async Task ProbeAsync_finds_the_installed_git_and_lfs()
    {
        GitTestContext context = GitTestContext.Shared;

        await context.GitEnv.ProbeAsync(context.Clients.Unscoped, CancellationToken.None);

        Assert.NotNull(context.GitEnv.GitVersion);
        Assert.True(context.GitEnv.GitVersion >= new Version(2, 40));
        Assert.True(File.Exists(context.GitEnv.GitPath));
    }

    [Fact]
    public void A_path_override_that_does_not_exist_is_reported_when_git_is_needed()
    {
        var environment = new GitEnvironment { GitPathOverride = @"C:\no\such\git.exe" };

        GitError error = Assert.Throws<GitError>(() => environment.GitPath);

        Assert.Contains("C:\\no\\such\\git.exe", error.Message);
    }

    [Fact]
    public void Clearing_the_override_goes_back_to_the_installed_git()
    {
        var environment = new GitEnvironment { GitPathOverride = @"C:\no\such\git.exe" };

        environment.GitPathOverride = null;

        Assert.True(File.Exists(environment.GitPath));
    }
}
