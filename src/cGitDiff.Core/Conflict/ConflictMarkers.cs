namespace cGitDiff.Core.Conflict;

/// <summary>The marker lines git writes into a conflicted file at the default marker size.</summary>
public static class ConflictMarkers
{
    public const string Open = "<<<<<<<";
    public const string BaseSeparator = "|||||||";
    public const string Separator = "=======";
    public const string Close = ">>>>>>>";
}
