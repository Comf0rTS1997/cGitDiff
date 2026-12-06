using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Patch;

/// <summary>Previews and applies a patch file with git apply and git am.</summary>
public interface IPatchService
{
    /// <summary>Lists the files the patch touches and says whether it applies cleanly; an unreadable patch is a result, not an exception.</summary>
    Task<PatchCheckResult> CheckAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken);

    /// <summary>Applies the patch; a git am that stops returns a failed result with CanAbort, and git am refuses with a GitError while another operation is in progress.</summary>
    Task<PatchApplyResult> ApplyAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken);

    /// <summary>Ends a git am session that stopped and restores the branch.</summary>
    Task AbortAmAsync(RepoContext repo, CancellationToken cancellationToken);
}
