using cGitDiff.Core.Conflict;

namespace cGitDiff.Conflict;

/// <summary>The command parameter of the Use menu: which chunk, and how to resolve it.</summary>
public sealed record ConflictChunkChoice(int Index, ConflictResolution Resolution);
