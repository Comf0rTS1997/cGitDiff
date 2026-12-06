using cGitDiff.Core.Diff;
using cGitDiff.Core.History;

namespace cGitDiff.Core.FileHistory;

/// <summary>One commit that touched the file; Path is the file's path in that commit and OldPath is set when the commit renamed it.</summary>
public sealed record FileHistoryEntry(HistoryCommitHeader Header, string Path, string? OldPath, DiffFileChangeStatus Status);
