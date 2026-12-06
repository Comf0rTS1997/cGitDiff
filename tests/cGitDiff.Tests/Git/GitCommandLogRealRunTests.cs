namespace cGitDiff.Tests.Git;

/// <summary>The command log records what git was really started with and every run that failed, whatever the exception.</summary>
public sealed class GitCommandLogRealRunTests : IDisposable
{
    private const string SignatureOverride = "log.showSignature=false";
    private const string ProgressAlias = "alias.progress=!echo 'Receiving objects: 50% (1/2)' >&2";

    private readonly GitTestContext context = new();
    private readonly TempRepo repo;

    public GitCommandLogRealRunTests()
    {
        repo = TempRepo.Init(context);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_version_probe_goes_through_the_client_and_is_logged_with_its_real_argv()
    {
        var environment = new GitEnvironment();
        GitTestEnvironment.Apply(environment);
        context.Log.Clear();

        await environment.ProbeAsync(context.Clients.Unscoped, CancellationToken.None);

        Assert.NotNull(environment.GitVersion);
        Assert.Equal(
            [$"git -c {SignatureOverride} --version", $"git -c {SignatureOverride} lfs version"],
            context.Log.Entries.Select(entry => entry.CommandLine));
        Assert.All(context.Log.Entries, entry => Assert.Equal(GitAccess.Read, entry.Access));
    }

    [Fact]
    public async Task A_run_is_logged_with_the_override_in_its_command_line_while_Args_stay_the_callers()
    {
        repo.CommitFile("a.txt", "1", "first");
        context.Log.Clear();

        await context.Clients.Unscoped.RunAsync(repo.ReadRequestFor("log", "--format=%s", "--max-count=1"), CancellationToken.None);

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries, candidate => candidate.Args.Contains("log"));
        Assert.Equal(["log", "--format=%s", "--max-count=1"], entry.Args);
        Assert.Equal(["-c", SignatureOverride, "log", "--format=%s", "--max-count=1"], entry.LaunchedArgs);
        Assert.Equal($"git -c {SignatureOverride} log --format=%s --max-count=1", entry.CommandLine);
    }

    [Fact]
    public async Task A_run_that_fails_with_an_exception_other_than_a_git_error_is_still_logged()
    {
        GitRequest request = repo.WriteRequestFor("-c", ProgressAlias, "progress") with { Progress = new ThrowingProgress() };

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Clients.Unscoped.RunAsync(request, CancellationToken.None));

        GitCommandLogEntry entry = Assert.Single(context.Log.Entries, candidate => candidate.Args.Contains("progress"));
        Assert.True(entry.Failed);
        Assert.Contains(ThrowingProgress.Message, entry.Stderr, StringComparison.Ordinal);
    }

    private sealed class ThrowingProgress : IProgress<GitProgress>
    {
        public const string Message = "the progress sink broke";

        public void Report(GitProgress value)
        {
            throw new InvalidOperationException(Message);
        }
    }
}
