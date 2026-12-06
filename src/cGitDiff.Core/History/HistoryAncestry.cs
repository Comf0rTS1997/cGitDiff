namespace cGitDiff.Core.History;

/// <summary>The answer to "is this commit an ancestor of that one" over the commits loaded so far.</summary>
public enum HistoryAncestry
{
    Yes,
    No,
    Unknown,
}
