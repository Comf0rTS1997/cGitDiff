using cGitDiff.Workspace;

namespace cGitDiff.Blame;

/// <summary>The parameter of a navigation to the Blame page; Revision blames that commit, or the working file when null.</summary>
public sealed record BlamePageRequest(string Path, string? Revision, int? Line) : IWorkspacePageRequestText
{
    private const char Separator = '|';
    private const int FieldCount = 3;

    /// <summary>The text is revision, line and path, with the path last because it may hold any character.</summary>
    public string ToPageText()
    {
        return string.Join(Separator, Revision ?? string.Empty, Line?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, Path);
    }

    public static object? Parse(string text)
    {
        string[] fields = text.Split(Separator, FieldCount);

        if (fields.Length != FieldCount || fields[FieldCount - 1].Length == 0)
        {
            return null;
        }

        int? line = int.TryParse(fields[1], System.Globalization.CultureInfo.InvariantCulture, out int parsed) ? parsed : null;
        return new BlamePageRequest(fields[2], fields[0].Length == 0 ? null : fields[0], line);
    }
}
