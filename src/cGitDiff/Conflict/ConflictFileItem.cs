using cGitDiff.Core.Conflict;
using cGitDiff.Core.Status;

namespace cGitDiff.Conflict;

/// <summary>One row of the conflict list.</summary>
public sealed class ConflictFileItem
{
    public ConflictFileItem(ConflictFileEntry entry)
    {
        Entry = entry;
        Path = entry.Path;
        FileName = System.IO.Path.GetFileName(entry.Path);
        Directory = System.IO.Path.GetDirectoryName(entry.Path)?.Replace('\\', '/') ?? string.Empty;
        KindText = TextOf(entry.Kind);
    }

    public ConflictFileEntry Entry { get; }

    public string Path { get; }

    public string FileName { get; }

    public string Directory { get; }

    public string KindText { get; }

    public static string TextOf(StatusConflictKind kind)
    {
        return kind switch
        {
            StatusConflictKind.BothModified => "Both modified",
            StatusConflictKind.BothAdded => "Both added",
            StatusConflictKind.BothDeleted => "Both deleted",
            StatusConflictKind.AddedByUs => "Added by us",
            StatusConflictKind.AddedByThem => "Added by them",
            StatusConflictKind.DeletedByUs => "Deleted by us, changed by them",
            StatusConflictKind.DeletedByThem => "Changed by us, deleted by them",
            _ => string.Empty,
        };
    }
}
