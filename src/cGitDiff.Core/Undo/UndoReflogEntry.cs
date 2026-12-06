using cGitDiff.Core.Git;

namespace cGitDiff.Core.Undo;

/// <summary>One reflog line: the commit the ref pointed at after the entry, and git's reason for the move.</summary>
internal sealed record UndoReflogEntry(GitObjectId Id, string Subject);
