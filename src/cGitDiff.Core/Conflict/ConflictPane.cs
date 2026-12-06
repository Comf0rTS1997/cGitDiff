namespace cGitDiff.Core.Conflict;

/// <summary>The text of one pane and where each conflict chunk sits in it.</summary>
public sealed record ConflictPane(string Text, IReadOnlyList<ConflictLineRange> ChunkRanges);
