namespace cGitDiff.Core.Diff;

/// <summary>Names for the two sides of a diff that are not commits, for use as the rev of IDiffService.GetBlobAsync.</summary>
public static class DiffRevisions
{
    /// <summary>The index copy of a file.</summary>
    public const string Index = "";

    /// <summary>The copy on disk, which is read directly and never through git.</summary>
    public const string WorkingTree = "<working tree>";
}
