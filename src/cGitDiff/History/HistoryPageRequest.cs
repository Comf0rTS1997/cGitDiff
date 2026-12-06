using cGitDiff.Core.Git;

namespace cGitDiff.History;

/// <summary>The parameter of a navigation to the History page: select a commit, or the commit a ref points at.</summary>
public sealed record HistoryPageRequest(GitObjectId? CommitId, string? RefName);