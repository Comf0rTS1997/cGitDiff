namespace cGitDiff.Conflict;

/// <summary>The parameter of a navigation to the Conflict page; Path selects that file, or the first conflicted one when null.</summary>
public sealed record ConflictPageRequest(string? Path);