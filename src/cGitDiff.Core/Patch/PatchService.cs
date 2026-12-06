using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Patch;

/// <summary>Previews with git apply --check --numstat and applies with git apply or git am.</summary>
public sealed class PatchService : IPatchService
{
    private const string PatchLabel = "A patch file";
    private const string IndexSwitch = "--index";

    private readonly IGitClientFactory clients;
    private readonly RepoStateReader states;
    private readonly PatchAmPreview amPreview;

    public PatchService(IGitClientFactory clients, RepoStateReader states)
    {
        this.clients = clients;
        this.states = states;
        amPreview = new PatchAmPreview(clients, Path.GetTempPath());
    }

    public async Task<PatchCheckResult> CheckAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken)
    {
        string patch = MergeArgument.Require(patchPath, PatchLabel);
        IGitClient client = clients.For(repo);
        IReadOnlyList<PatchFileChange> files;

        try
        {
            GitResult listing = await client.RunAsync(repo.ReadRequest("apply", "--numstat", "-z", patch), cancellationToken).ConfigureAwait(false);
            files = PatchNumstatParser.Parse(listing.StdoutText);
        }
        catch (GitError unreadable)
        {
            return PatchCheckResult.Unreadable(unreadable.Message);
        }

        if (mode != PatchApplyMode.Commit)
        {
            return await TryApplyAsync(repo, client, files, mode, patch, cancellationToken).ConfigureAwait(false);
        }

        string? blocked = BlockingProblem((await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false)).Kind);

        if (blocked is not null)
        {
            return new PatchCheckResult(files, 0, false, blocked);
        }

        PatchAmPreviewResult preview = await amPreview.RunAsync(repo, patch, cancellationToken).ConfigureAwait(false);
        return new PatchCheckResult(files, preview.PatchCount, preview.Problem is null, preview.Problem);
    }

    public async Task<PatchApplyResult> ApplyAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken)
    {
        string patch = MergeArgument.Require(patchPath, PatchLabel);
        IGitClient client = clients.For(repo);

        if (mode != PatchApplyMode.Commit)
        {
            await client.RunAsync(repo.WriteRequest(ApplyArguments(mode, patch)), cancellationToken).ConfigureAwait(false);
            return PatchApplyResult.Success();
        }

        return await AmAsync(repo, client, patch, cancellationToken).ConfigureAwait(false);
    }

    public Task AbortAmAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return clients.For(repo).RunAsync(repo.WriteRequest("am", "--abort"), cancellationToken);
    }

    private static string[] ApplyArguments(PatchApplyMode mode, string patch)
    {
        return mode == PatchApplyMode.WorkingTreeAndIndex ? ["apply", IndexSwitch, patch] : ["apply", patch];
    }

    private static async Task<PatchCheckResult> TryApplyAsync(
        RepoContext repo,
        IGitClient client,
        IReadOnlyList<PatchFileChange> files,
        PatchApplyMode mode,
        string patch,
        CancellationToken cancellationToken)
    {
        string[] arguments = mode == PatchApplyMode.WorkingTreeAndIndex ? ["apply", "--check", IndexSwitch, patch] : ["apply", "--check", patch];

        try
        {
            await client.RunAsync(repo.ReadRequest(arguments), cancellationToken).ConfigureAwait(false);
            return new PatchCheckResult(files, 1, true, null);
        }
        catch (GitError rejected)
        {
            return new PatchCheckResult(files, 1, false, rejected.Message);
        }
    }

    private static string? BlockingProblem(RepoStateKind kind)
    {
        return kind switch
        {
            RepoStateKind.Am => "A git am is already in progress in this repository. Continue or abort it first, then apply this patch.",
            RepoStateKind.Merge => BlockedBy("merge"),
            RepoStateKind.Rebase => BlockedBy("rebase"),
            RepoStateKind.CherryPick => BlockedBy("cherry-pick"),
            RepoStateKind.Revert => BlockedBy("revert"),
            _ => null,
        };
    }

    private static string BlockedBy(string operation)
    {
        return $"A {operation} is in progress in this repository. Finish or abort it before applying a patch as commits.";
    }

    private async Task<PatchApplyResult> AmAsync(RepoContext repo, IGitClient client, string patch, CancellationToken cancellationToken)
    {
        RepoState before = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        if (BlockingProblem(before.Kind) is { } blocked)
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, blocked);
        }

        try
        {
            await client.RunAsync(repo.WriteRequest("am", patch), cancellationToken).ConfigureAwait(false);
            return PatchApplyResult.Success();
        }
        catch (GitError stopped)
        {
            RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

            if (state.Kind != RepoStateKind.Am)
            {
                throw;
            }

            return new PatchApplyResult(false, stopped.Message, true);
        }
    }
}
