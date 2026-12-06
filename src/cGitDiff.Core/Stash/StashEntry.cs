using cGitDiff.Core.Git;

namespace cGitDiff.Core.Stash;

/// <summary>One stash; Index is its position in `stash list` (0 is the newest), Branch is null when it was made on a detached HEAD.</summary>
public sealed record StashEntry(int Index, GitObjectId Id, string Message, string? Branch, DateTimeOffset Time);
