namespace cGitDiff.Changes;

/// <summary>The parameter of a navigation to the Changes page; Path selects that file when it is listed.</summary>
public sealed record ChangesPageRequest(string? Path);