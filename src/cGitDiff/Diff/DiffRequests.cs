namespace cGitDiff.Diff;

/// <summary>A request about a file at a line, such as open it or blame it; Line is 0 when not tied to a line.</summary>
public sealed record DiffFileRequest(string Path, int Line);

/// <summary>A request to copy or save the patch text of a file diff.</summary>
public sealed record DiffPatchRequest(string Path, string Patch);

/// <summary>Which way the next or previous change lies.</summary>
public enum DiffNavigationDirection
{
    Previous,
    Next,
}