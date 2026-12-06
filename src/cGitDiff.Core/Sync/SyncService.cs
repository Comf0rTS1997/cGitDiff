using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Sync;

/// <summary>Fetches, pulls and pushes through git, forcing only ever with a lease that checks the remote branch was integrated.</summary>
public sealed partial class SyncService : ISyncService
{
    private const string RemoteName = "A remote name";
    private const string BranchName = "A branch name";
    private const int MissingRefExitCode = 1;
    private const string ForcedRefspecPrefix = "+";

    private readonly IGitClientFactory clients;
    private readonly MergeOperationRunner runner;

    public SyncService(IGitClientFactory clients, MergeOperationRunner runner)
    {
        this.clients = clients;
        this.runner = runner;
    }

    public async Task FetchAsync(RepoContext repo, SyncFetchRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        GitRequest git = repo.WriteRequest([.. BuildFetchArguments(request)]) with { Progress = progress, NonInteractive = request.NonInteractive, CancelKillsWrite = true };
        await clients.For(repo).RunAsync(git, cancellationToken).ConfigureAwait(false);
    }

    private static List<string> BuildFetchArguments(SyncFetchRequest request)
    {
        var args = new List<string> { "fetch", "--progress" };

        if (request.Branch is not null)
        {
            args.AddRange(BranchFetchArguments(request.Remote, request.Branch));
            return args;
        }

        if (request.Prune)
        {
            args.Add("--prune");
        }

        args.Add(request.Remote is null ? "--all" : MergeArgument.Require(request.Remote, RemoteName));
        return args;
    }

    private static string[] BranchFetchArguments(string? remote, string branch)
    {
        if (remote is null)
        {
            throw new ArgumentException($"Fetching the branch {branch} needs the remote it comes from.", nameof(remote));
        }

        string remoteName = MergeArgument.Require(remote, RemoteName);
        string branchName = MergeArgument.Require(branch, BranchName);
        string refspec = $"{ForcedRefspecPrefix}{RepoRefNames.LocalBranchPrefix}{branchName}:{RepoRefNames.RemoteBranchPrefix}{remoteName}/{branchName}";
        return [remoteName, refspec];
    }

    public async Task PushAsync(RepoContext repo, SyncPushRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        string remote = MergeArgument.Require(request.Remote, RemoteName);

        if (request.TagsOnly)
        {
            await PushTagsAsync(repo, request, remote, progress, cancellationToken).ConfigureAwait(false);
            return;
        }

        string branch = MergeArgument.Require(request.Branch, BranchName);
        string destination = MergeArgument.Require(request.Destination ?? branch, BranchName);
        GitRequest git = repo.WriteRequest([.. BuildPushArguments(request, remote, branch, destination)]) with { Progress = progress, CancelKillsWrite = true };

        try
        {
            await RunPushAsync(repo, git, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A cancel that lands after git finished must not report a push that went through as cancelled.
            if (await HasLandedAsync(repo, remote, branch, destination).ConfigureAwait(false))
            {
                return;
            }

            throw;
        }
    }

    private static List<string> BuildPushArguments(SyncPushRequest request, string remote, string branch, string destination)
    {
        string source = RepoRefNames.LocalBranchPrefix + branch;
        string target = RepoRefNames.LocalBranchPrefix + destination;
        var args = new List<string> { "push", "--progress" };

        if (request.SetUpstream)
        {
            args.Add("--set-upstream");
        }

        if (request.ForceWithLease)
        {
            args.AddRange([$"--force-with-lease={target}", "--force-if-includes"]);
        }

        if (request.PushTags)
        {
            args.Add("--tags");
        }

        args.AddRange([remote, $"{source}:{target}"]);
        return args;
    }

    private async Task PushTagsAsync(RepoContext repo, SyncPushRequest request, string remote, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        if (request.SetUpstream || request.ForceWithLease)
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, "A tags-only push cannot set an upstream or force.");
        }

        GitRequest git = repo.WriteRequest("push", "--progress", "--tags", remote) with { Progress = progress, CancelKillsWrite = true };
        await RunPushAsync(repo, git, cancellationToken).ConfigureAwait(false);
    }

    private async Task RunPushAsync(RepoContext repo, GitRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError error) when (SyncPushRejection.TryParse(error, out SyncPushRejection? rejection))
        {
            throw new GitError(error.Args, error.ExitCode, error.Stderr, rejection.Message);
        }
    }

    private async Task<bool> HasLandedAsync(RepoContext repo, string remote, string branch, string destination)
    {
        GitObjectId local = await ReadRefAsync(repo, RepoRefNames.LocalBranchPrefix + branch).ConfigureAwait(false);
        GitObjectId tracked = await ReadRefAsync(repo, $"{RepoRefNames.RemoteBranchPrefix}{remote}/{destination}").ConfigureAwait(false);
        return !local.IsEmpty && local == tracked;
    }

    private async Task<GitObjectId> ReadRefAsync(RepoContext repo, string refName)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", refName) with { AcceptedExitCodes = [MissingRefExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, CancellationToken.None).ConfigureAwait(false);
        return result.ExitCode == 0 ? GitObjectId.Parse(result.StdoutText.Trim()) : GitObjectId.Empty;
    }
}
