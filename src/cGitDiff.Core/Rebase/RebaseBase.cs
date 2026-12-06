namespace cGitDiff.Core.Rebase;

/// <summary>Where an interactive rebase starts: after the commit Onto, or at the very first commit for the root.</summary>
public sealed record RebaseBase(string? Onto)
{
    public static RebaseBase Root { get; } = new((string?)null);

    public bool IsRoot => Onto is null;

    /// <summary>The base that makes the commit the first one of the rebase.</summary>
    public static RebaseBase ParentOf(string commit)
    {
        return new RebaseBase(commit + "^");
    }
}
