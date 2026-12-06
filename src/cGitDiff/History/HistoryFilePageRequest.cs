using cGitDiff.Workspace;

namespace cGitDiff.History;

/// <summary>The parameter of a navigation to the File history page: the file and the commit the list starts at, or HEAD when null.</summary>
public sealed record HistoryFilePageRequest(string Path, string? Revision) : IWorkspacePageRequestText
{
    private const char Separator = '|';
    private const int FieldCount = 2;

    /// <summary>The text is revision and path, with the path last because it may hold any character.</summary>
    public string ToPageText()
    {
        return string.Join(Separator, Revision ?? string.Empty, Path);
    }

    public static object? Parse(string text)
    {
        string[] fields = text.Split(Separator, FieldCount);

        if (fields.Length != FieldCount || fields[1].Length == 0)
        {
            return null;
        }

        return new HistoryFilePageRequest(fields[1], fields[0].Length == 0 ? null : fields[0]);
    }
}
