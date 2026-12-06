using cGitDiff.Core.Git;

namespace cGitDiff.Core.Commit;

/// <summary>The commit a commit request created.</summary>
public sealed record CommitResult(GitObjectId Id, string Summary);
