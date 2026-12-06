namespace cGitDiff.Core.Blame;

/// <summary>One blame run; a null Revision blames the working copy including its uncommitted lines.</summary>
public sealed record BlameRequest(string Path, string? Revision, BlameOptions Options);
