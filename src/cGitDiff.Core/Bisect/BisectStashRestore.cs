namespace cGitDiff.Core.Bisect;

/// <summary>What became of the stash made when a bisect started, with a plain note when it is still in the stash list.</summary>
public sealed record BisectStashRestore(BisectStashOutcome Outcome, string? Note);
