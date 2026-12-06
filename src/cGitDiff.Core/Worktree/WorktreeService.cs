using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Worktree;

/// <summary>Adds, removes, locks, moves, prunes and repairs worktrees with git worktree.</summary>
public sealed class WorktreeService : IWorktreeService
{
    private const string FolderName = "A worktree folder";
    private const string BranchName = "A branch name";
    private const string StartPointName = "A start point";
    private const string RemovingPrefix = "Removing ";

    private readonly IGitClientFactory clients;

    public WorktreeService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task AddAsync(RepoContext repo, WorktreeAddRequest request, CancellationToken cancellationToken)
    {
        await RunAsync(repo, BuildAdd(repo, request), cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken)
    {
        string folder = MergeArgument.Require(path, FolderName);
        GitRequest request = force
            ? repo.WriteRequest("worktree", "remove", "--force", folder)
            : repo.WriteRequest("worktree", "remove", folder);
        await RunAsync(repo, request, cancellationToken).ConfigureAwait(false);
    }

    public async Task LockAsync(RepoContext repo, string path, string? reason, CancellationToken cancellationToken)
    {
        var args = new List<string> { "worktree", "lock" };

        if (!string.IsNullOrWhiteSpace(reason))
        {
            args.AddRange(["--reason", reason]);
        }

        args.Add(MergeArgument.Require(path, FolderName));
        await RunAsync(repo, repo.WriteRequest([.. args]), cancellationToken).ConfigureAwait(false);
    }

    public async Task UnlockAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        await RunAsync(repo, repo.WriteRequest("worktree", "unlock", MergeArgument.Require(path, FolderName)), cancellationToken).ConfigureAwait(false);
    }

    public async Task MoveAsync(RepoContext repo, string path, string newPath, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("worktree", "move", MergeArgument.Require(path, FolderName), MergeArgument.Require(newPath, FolderName));
        await RunAsync(repo, request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> PruneAsync(RepoContext repo, bool dryRun, CancellationToken cancellationToken)
    {
        GitResult preview = await RunAsync(repo, repo.WriteRequest("worktree", "prune", "--dry-run", "--verbose"), cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> doomed = ParsePruneList(preview);

        if (!dryRun && doomed.Count > 0)
        {
            await RunAsync(repo, repo.WriteRequest("worktree", "prune"), cancellationToken).ConfigureAwait(false);
        }

        return doomed;
    }

    public async Task RepairAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        await RunAsync(repo, repo.WriteRequest("worktree", "repair"), cancellationToken).ConfigureAwait(false);
    }

    private static GitRequest BuildAdd(RepoContext repo, WorktreeAddRequest request)
    {
        var args = new List<string> { "worktree", "add" };

        if (request.Lock)
        {
            args.Add("--lock");

            if (!string.IsNullOrWhiteSpace(request.LockReason))
            {
                args.AddRange(["--reason", request.LockReason]);
            }
        }

        AddTarget(args, request);
        return repo.WriteRequest([.. args]);
    }

    private static void AddTarget(List<string> args, WorktreeAddRequest request)
    {
        string folder = MergeArgument.Require(request.Path, FolderName);

        switch (request.BranchMode)
        {
            case WorktreeBranchMode.Existing:
                args.AddRange([folder, MergeArgument.Require(request.Branch, BranchName)]);
                break;
            case WorktreeBranchMode.New:
                args.AddRange(["--no-track", "-b", MergeArgument.Require(request.Branch, BranchName), folder]);
                AddStartPoint(args, request.StartPoint);
                break;
            case WorktreeBranchMode.Detached:
                args.AddRange(["--detach", folder]);
                AddStartPoint(args, request.StartPoint);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), request.BranchMode, null);
        }
    }

    private static void AddStartPoint(List<string> args, string? startPoint)
    {
        if (!string.IsNullOrWhiteSpace(startPoint))
        {
            args.Add(MergeArgument.Require(startPoint, StartPointName));
        }
    }

    private static IReadOnlyList<string> ParsePruneList(GitResult result)
    {
        return (result.StdoutText + "\n" + result.Stderr)
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith(RemovingPrefix, StringComparison.Ordinal))
            .Select(line => line[RemovingPrefix.Length..])
            .ToArray();
    }

    private Task<GitResult> RunAsync(RepoContext repo, GitRequest request, CancellationToken cancellationToken)
    {
        return clients.For(repo).RunAsync(request, cancellationToken);
    }
}
