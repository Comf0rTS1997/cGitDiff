namespace cGitDiff.Core.Lfs;

/// <summary>One lock on the LFS server; Path is relative to the repository root with forward slashes.</summary>
public sealed record LfsLock(string Id, string Path, string Owner, bool IsMine, DateTimeOffset? LockedAt);
