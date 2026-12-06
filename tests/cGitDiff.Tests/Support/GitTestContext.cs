using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Support;

/// <summary>A real git backend wired with the isolated test environment, so tests never see the machine's git config.</summary>
public sealed class GitTestContext
{
    private static readonly Lazy<GitTestContext> shared = new(() => new GitTestContext());

    public GitTestContext()
    {
        GitEnv = new GitEnvironment();
        GitTestEnvironment.Apply(GitEnv);
        Log = new GitCommandLog();
        Runner = new GitRunner(GitEnv);
        Clients = new GitClientFactory(Runner, Log);
        Locator = new RepoLocator(Clients);
    }

    public static GitTestContext Shared => shared.Value;

    public GitEnvironment GitEnv { get; }

    public GitCommandLog Log { get; }

    public GitRunner Runner { get; }

    public GitClientFactory Clients { get; }

    public RepoLocator Locator { get; }

    public Task<RepoContext> OpenAsync(string path)
    {
        return Locator.OpenAsync(path, CancellationToken.None);
    }
}
