namespace cGitDiff.Core.Lfs;

/// <summary>The LFS state of one path; LockOwner is null when nobody holds a lock.</summary>
public sealed record LfsMark(bool IsTracked, string? LockOwner, bool IsLockedByMe)
{
    public bool IsLocked => LockOwner is not null;
}
