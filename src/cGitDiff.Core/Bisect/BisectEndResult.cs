namespace cGitDiff.Core.Bisect;

/// <summary>How ending a bisect went; Branch is the branch it went back to, or null when it started on a bare commit.</summary>
public sealed record BisectEndResult(string? Branch, BisectStashOutcome Stash, string? StashNote);
