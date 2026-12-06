using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>One line of a reflog; Index 0 is the newest.</summary>
public sealed record HistoryReflogEntry(int Index, GitObjectId NewId, GitObjectId OldId, string Message, DateTimeOffset Time);
