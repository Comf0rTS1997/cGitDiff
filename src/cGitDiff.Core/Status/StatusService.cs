using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Status;

/// <summary>Reads porcelain v2 status by streaming git's NUL-separated records straight into the parser.</summary>
public sealed class StatusService : IStatusService, IStatusWorktreeCounter
{
    private const string UntrackedNo = "--untracked-files=no";
    private const string UntrackedNormal = "--untracked-files=normal";
    private const string UntrackedAll = "--untracked-files=all";

    private readonly IGitClientFactory clients;

    public StatusService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);
    }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        return ReadAsync(clients.For(repo), repo.WorktreeRoot, untracked, cancellationToken);
    }

    public async Task<StatusCounts> CountAsync(string worktreePath, CancellationToken cancellationToken)
    {
        StatusWorkingTree status = await ReadAsync(clients.Unscoped, worktreePath, StatusUntrackedMode.Normal, cancellationToken).ConfigureAwait(false);
        int staged = 0;
        int unstaged = 0;
        int conflicted = 0;

        foreach (StatusEntry entry in status.Entries)
        {
            staged += entry.IsStaged ? 1 : 0;
            unstaged += entry.IsUnstaged ? 1 : 0;
            conflicted += entry.IsConflicted ? 1 : 0;
        }

        return new StatusCounts(staged, unstaged, conflicted);
    }

    private static async Task<StatusWorkingTree> ReadAsync(IGitClient client, string worktreePath, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        GitRequest request = GitRequest.Read(
            worktreePath,
            "status",
            "--porcelain=v2",
            "-z",
            "--branch",
            "--find-renames",
            UntrackedArgument(untracked)) with { Delimiter = GitDelimiter.Nul };

        var parser = new StatusParser();

        await foreach (GitRecord record in client.StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            parser.Add(record.Span);
        }

        return parser.Build();
    }

    private static string UntrackedArgument(StatusUntrackedMode mode)
    {
        return mode switch
        {
            StatusUntrackedMode.No => UntrackedNo,
            StatusUntrackedMode.Normal => UntrackedNormal,
            StatusUntrackedMode.All => UntrackedAll,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown untracked mode."),
        };
    }
}
