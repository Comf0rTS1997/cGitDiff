using System.Text.Json;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Asks the LFS server for the locks; a server failure becomes a snapshot with an error, never an exception.</summary>
internal sealed class LfsLockReader : ILfsLockReader
{
    private const string UserNameKey = "user.name";
    private const int KeyMissingExitCode = 1;

    private readonly IGitClientFactory clients;
    private readonly TimeProvider time;

    public LfsLockReader(IGitClientFactory clients, TimeProvider time)
    {
        this.clients = clients;
        this.time = time;
    }

    public async Task<LfsLockSnapshot> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<LfsLock> verified = await ReadVerifiedAsync(repo, cancellationToken).ConfigureAwait(false);
            return new LfsLockSnapshot(verified, time.GetUtcNow(), null);
        }
        catch (Exception verifyFailure) when (verifyFailure is GitError or JsonException)
        {
            return await ReadPlainAsync(repo, verifyFailure, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<LfsLockSnapshot> ReadPlainAsync(RepoContext repo, Exception verifyFailure, CancellationToken cancellationToken)
    {
        try
        {
            string? user = await ReadUserNameAsync(repo, cancellationToken).ConfigureAwait(false);
            GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("lfs", "locks", "--json"), cancellationToken).ConfigureAwait(false);
            return new LfsLockSnapshot(LfsLockParser.ParsePlain(result.StdoutText, user), time.GetUtcNow(), null);
        }
        catch (Exception plainFailure) when (plainFailure is GitError or JsonException)
        {
            return LfsLockSnapshot.Failed(verifyFailure.Message, time.GetUtcNow());
        }
    }

    private async Task<IReadOnlyList<LfsLock>> ReadVerifiedAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("lfs", "locks", "--verify", "--json"), cancellationToken).ConfigureAwait(false);
        return LfsLockParser.ParseVerified(result.StdoutText);
    }

    private async Task<string?> ReadUserNameAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("config", "--get", UserNameKey) with { AcceptedExitCodes = [KeyMissingExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string name = result.StdoutText.Trim();
        return name.Length == 0 ? null : name;
    }
}
