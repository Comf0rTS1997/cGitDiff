using cGitDiff.Core.Diff;

namespace cGitDiff.History;

/// <summary>One file of the details pane: the name, the folder and a one-letter status for the list.</summary>
public sealed record HistoryFileRow(DiffFileChange Change)
{
    private const string ModifiedLetter = "M";
    private const string AddedLetter = "A";
    private const string DeletedLetter = "D";
    private const string RenamedLetter = "R";
    private const string CopiedLetter = "C";
    private const string TypeChangedLetter = "T";
    private const string UnmergedLetter = "U";

    public string Path => Change.Path;

    public DiffFileChangeStatus Status => Change.Status;

    public string Name => System.IO.Path.GetFileName(Change.Path);

    public string Folder => System.IO.Path.GetDirectoryName(Change.Path)?.Replace('\\', '/') ?? string.Empty;

    /// <summary>The path a renamed file came from, shown in the tooltip.</summary>
    public string Tooltip => Change.OldPath is null ? Change.Path : $"{Change.OldPath} → {Change.Path}";

    public string StatusLetter => Change.Status switch
    {
        DiffFileChangeStatus.Added => AddedLetter,
        DiffFileChangeStatus.Deleted => DeletedLetter,
        DiffFileChangeStatus.Renamed => RenamedLetter,
        DiffFileChangeStatus.Copied => CopiedLetter,
        DiffFileChangeStatus.TypeChanged => TypeChangedLetter,
        DiffFileChangeStatus.Unmerged => UnmergedLetter,
        _ => ModifiedLetter,
    };
}
