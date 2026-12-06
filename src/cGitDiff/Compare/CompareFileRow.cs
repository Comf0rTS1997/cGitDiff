using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.History;

namespace cGitDiff.Compare;

/// <summary>One file of a comparison, drawn like a file of the History details.</summary>
public sealed class CompareFileRow : CompareRow
{
    private const string UntrackedSuffix = " (untracked)";

    private readonly HistoryFileRow row;

    public CompareFileRow(CompareFile file)
    {
        File = file;
        row = new HistoryFileRow(file.Change);
    }

    public CompareFile File { get; }

    public string Path => File.Change.Path;

    public string? OldPath => File.Change.OldPath;

    public bool IsUntracked => File.IsUntracked;

    public DiffFileChangeStatus Status => File.Change.Status;

    public string Name => row.Name;

    public string Folder => row.Folder;

    public string StatusLetter => row.StatusLetter;

    public string Tooltip => File.IsUntracked ? row.Tooltip + UntrackedSuffix : row.Tooltip;
}
