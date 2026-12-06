using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Runs the git lfs commands of the app and keeps the lock cache in step with them.</summary>
internal sealed class LfsService : ILfsService
{
    private const string PatternLabel = "A pattern";
    private const string PathLabel = "A file path";
    private const char Slash = '/';

    private readonly IGitClientFactory clients;
    private readonly LfsStatusReader statusReader;
    private readonly LfsAttributesReader attributesReader;
    private readonly LfsLockCache lockCache;

    public LfsService(IGitClientFactory clients, LfsStatusReader statusReader, LfsAttributesReader attributesReader, LfsLockCache lockCache)
    {
        this.clients = clients;
        this.statusReader = statusReader;
        this.attributesReader = attributesReader;
        this.lockCache = lockCache;
        lockCache.Changed += (_, e) => LocksChanged?.Invoke(this, e);
    }

    public event EventHandler<LfsLocksChangedEventArgs>? LocksChanged;

    public Task<LfsStatus> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return statusReader.ReadAsync(repo, cancellationToken);
    }

    public Task<IReadOnlyList<LfsPattern>> GetPatternsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return attributesReader.ReadAsync(repo, cancellationToken);
    }

    public Task TrackAsync(RepoContext repo, string pattern, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "lfs", "track", MergeArgument.Require(pattern, PatternLabel));
    }

    public Task UntrackAsync(RepoContext repo, LfsPattern pattern, CancellationToken cancellationToken)
    {
        string text = MergeArgument.Require(pattern.Pattern, PatternLabel);
        string folder = Path.Combine(repo.WorktreeRoot, Path.GetDirectoryName(pattern.Source.Replace(Slash, Path.DirectorySeparatorChar)) ?? string.Empty);
        GitRequest request = GitRequest.Write(folder, "lfs", "untrack", text);
        return clients.For(repo).RunAsync(request, cancellationToken);
    }

    public LfsLockSnapshot? PeekLocks(RepoContext repo)
    {
        return lockCache.Peek(repo);
    }

    public Task<LfsLockSnapshot> GetLocksAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return lockCache.RefreshAsync(repo, cancellationToken);
    }

    public void InvalidateLocks(RepoContext repo)
    {
        lockCache.Invalidate(repo);
    }

    public async Task LockAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        await WriteAsync(repo, cancellationToken, "lfs", "lock", MergeArgument.Require(path, PathLabel)).ConfigureAwait(false);
        await lockCache.RefreshAsync(repo, cancellationToken).ConfigureAwait(false);
    }

    public async Task UnlockAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken)
    {
        string target = MergeArgument.Require(path, PathLabel);

        if (force)
        {
            await WriteAsync(repo, cancellationToken, "lfs", "unlock", "--force", target).ConfigureAwait(false);
        }
        else
        {
            await WriteAsync(repo, cancellationToken, "lfs", "unlock", target).ConfigureAwait(false);
        }

        await lockCache.RefreshAsync(repo, cancellationToken).ConfigureAwait(false);
    }

    private Task WriteAsync(RepoContext repo, CancellationToken cancellationToken, params string[] args)
    {
        return clients.For(repo).RunAsync(repo.WriteRequest(args), cancellationToken);
    }
}
