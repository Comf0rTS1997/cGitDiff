using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Reads the content of one side of a diff target, for images and for expanding collapsed lines.</summary>
public interface IDiffContentReader
{
    /// <summary>Reads the file as that side of the target has it, with an LFS pointer replaced by the real content; throws when the side has no such file.</summary>
    Task<byte[]> ReadSideAsync(RepoContext repo, DiffTarget target, DiffSide side, string path, CancellationToken cancellationToken);

    /// <summary>The commit that the new side of the target is, such as the end of a range or a stash; null for the index or the working tree, or when it cannot be resolved.</summary>
    Task<GitObjectId?> ResolveNewSideCommitAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        return Task.FromResult<GitObjectId?>(null);
    }
}
