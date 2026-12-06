using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>A commit named by the short id and subject git shows for it, for the wording of an unfinished operation.</summary>
public sealed record RepoOperationCommit(GitObjectId Id, string ShortId, string Subject);
