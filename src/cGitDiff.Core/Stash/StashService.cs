using System.Collections.Concurrent;
using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Stash;

/// <summary>Lists, creates, applies and removes stashes with git stash, serializing the writes of one repository so an id is resolved and used without another stash slipping in.</summary>
public sealed class StashService : IStashService
{
    private const string StashRefName = "refs/stash";
    private const string BranchName = "A branch name";
    private const string LiteralPathspecs = "GIT_LITERAL_PATHSPECS";
    private const string Enabled = "1";
    private const int MissingRefExitCode = 1;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> writeLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly IGitClientFactory clients;
    private readonly MergeOperationRunner runner;

    public StashService(IGitClientFactory clients, MergeOperationRunner runner)
    {
        this.clients = clients;
        this.runner = runner;
    }

    public async Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("stash", "list", StashListParser.Format) with { Delimiter = GitDelimiter.LineFeed };
        var entries = new List<StashEntry>();

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            entries.Add(StashListParser.Parse(record));
        }

        return entries;
    }

    public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
    {
        return LockedAsync(repo, cancellationToken, () => PushCoreAsync(repo, request, cancellationToken));
    }

    public Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        return LockedByIdAsync(repo, stash, cancellationToken, index => ApplyCoreAsync(repo, index, mode, cancellationToken));
    }

    public Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        return LockedByIdAsync(repo, stash, cancellationToken, index => PopCoreAsync(repo, index, mode, cancellationToken));
    }

    public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        return LockedAsync(repo, cancellationToken, () => DropCoreAsync(repo, index, cancellationToken));
    }

    public Task DropAsync(RepoContext repo, GitObjectId stash, CancellationToken cancellationToken)
    {
        return LockedByIdAsync(repo, stash, cancellationToken, index => DropCoreAsync(repo, index, cancellationToken));
    }

    public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
    {
        return LockedAsync(repo, cancellationToken, () => BranchCoreAsync(repo, index, branchName, cancellationToken));
    }

    public Task BranchAsync(RepoContext repo, GitObjectId stash, string branchName, CancellationToken cancellationToken)
    {
        return LockedByIdAsync(repo, stash, cancellationToken, index => BranchCoreAsync(repo, index, branchName, cancellationToken));
    }

    public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        return ReadFilesAsync(repo, StashRef(index), cancellationToken);
    }

    public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, GitObjectId stash, CancellationToken cancellationToken)
    {
        return ReadFilesAsync(repo, stash.ToString(), cancellationToken);
    }

    private static GitRequest BuildPush(RepoContext repo, StashPushRequest request)
    {
        var args = new List<string> { "stash", "push" };

        AddSwitch(args, request.IncludeUntracked, "--include-untracked");
        AddSwitch(args, request.KeepIndex, "--keep-index");
        AddSwitch(args, request.StagedOnly, "--staged");

        if (!string.IsNullOrEmpty(request.Message))
        {
            args.AddRange(["--message", request.Message]);
        }

        if (request.Paths.Count == 0)
        {
            return repo.WriteRequest([.. args]);
        }

        args.AddRange(["--pathspec-from-file=-", "--pathspec-file-nul"]);
        byte[] stdin = Utf8.GetBytes(string.Concat(request.Paths.Select(path => path + '\0')));
        var environment = new Dictionary<string, string?> { [LiteralPathspecs] = Enabled };
        return repo.WriteRequest([.. args]) with { Stdin = stdin, Environment = environment };
    }

    private static void AddSwitch(List<string> args, bool enabled, string name)
    {
        if (enabled)
        {
            args.Add(name);
        }
    }

    private static string StashRef(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return $"stash@{{{index}}}";
    }

    private async Task<bool> PushCoreAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
    {
        GitObjectId before = await ReadTipAsync(repo, cancellationToken).ConfigureAwait(false);
        await clients.For(repo).RunAsync(BuildPush(repo, request), cancellationToken).ConfigureAwait(false);
        GitObjectId after = await ReadTipAsync(repo, cancellationToken).ConfigureAwait(false);
        return after != before;
    }

    private Task<MergeOperationOutcome> ApplyCoreAsync(RepoContext repo, int index, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        return runner.RunAsync(repo, RestoreRequest(repo, "apply", index, mode), cancellationToken);
    }

    private Task<MergeOperationOutcome> PopCoreAsync(RepoContext repo, int index, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        return runner.RunAsync(repo, RestoreRequest(repo, "pop", index, mode), cancellationToken);
    }

    private static GitRequest RestoreRequest(RepoContext repo, string verb, int index, StashRestoreMode mode)
    {
        return mode == StashRestoreMode.WithIndex
            ? repo.WriteRequest("stash", verb, "--index", StashRef(index))
            : repo.WriteRequest("stash", verb, StashRef(index));
    }

    private async Task<bool> DropCoreAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        await clients.For(repo).RunAsync(repo.WriteRequest("stash", "drop", StashRef(index)), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<bool> BranchCoreAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("stash", "branch", MergeArgument.Require(branchName, BranchName), StashRef(index));
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<IReadOnlyList<DiffFileChange>> ReadFilesAsync(RepoContext repo, string stash, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("stash", "show", "--include-untracked", "--name-status", "-z", stash);
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return StashFileParser.Parse(result.StdoutText);
    }

    private async Task<GitObjectId> ReadTipAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", StashRefName) with { AcceptedExitCodes = [MissingRefExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? GitObjectId.Parse(result.StdoutText.Trim()) : GitObjectId.Empty;
    }

    private async Task<T> LockedByIdAsync<T>(RepoContext repo, GitObjectId stash, CancellationToken cancellationToken, Func<int, Task<T>> write)
    {
        return await LockedAsync(
            repo,
            cancellationToken,
            async () =>
            {
                int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken).ConfigureAwait(false);
                return await write(index).ConfigureAwait(false);
            }).ConfigureAwait(false);
    }

    private async Task<T> LockedAsync<T>(RepoContext repo, CancellationToken cancellationToken, Func<Task<T>> work)
    {
        string key = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo.CommonDir));
        SemaphoreSlim gate = writeLocks.GetOrAdd(key, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }
}
