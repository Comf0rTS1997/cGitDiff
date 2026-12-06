using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using Wpf.Ui.Controls;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const char PathSeparator = '/';
    private const char ExtensionSeparator = '.';
    private const int MaxExtensionLength = 8;
    private const string ArrowText = " → ";

    public bool HasFile => Source is not null;

    /// <summary>True for a binary file, whose header says so in place of the line counts.</summary>
    public bool IsBinaryFile => Source?.IsBinary == true;

    public bool ShowLineCounts => !IsBinaryFile;

    /// <summary>The big icon of the message shown instead of a diff: a check when nothing changed, a warning when the diff cannot be shown.</summary>
    public SymbolRegular MessageSymbol => State switch
    {
        DiffViewState.NoChanges => SymbolRegular.CheckmarkCircle24,
        DiffViewState.Failed => SymbolRegular.ErrorCircle24,
        DiffViewState.Gated => SymbolRegular.Warning24,
        DiffViewState.LfsMissing => SymbolRegular.CloudArrowDown24,
        _ => SymbolRegular.Document24,
    };

    public DiffFileChangeStatus? StatusKind => Source?.Status;

    public string StatusLetter => Source?.Status switch
    {
        DiffFileChangeStatus.Added => "A",
        DiffFileChangeStatus.Deleted => "D",
        DiffFileChangeStatus.Renamed => "R",
        DiffFileChangeStatus.Copied => "C",
        DiffFileChangeStatus.TypeChanged => "T",
        DiffFileChangeStatus.Unmerged => "U",
        DiffFileChangeStatus.Modified => "M",
        _ => string.Empty,
    };

    public string PathDirectory
    {
        get
        {
            string path = Source?.Path ?? string.Empty;
            int slash = path.LastIndexOf(PathSeparator);
            return slash < 0 ? string.Empty : path[..(slash + 1)];
        }
    }

    public string PathName
    {
        get
        {
            string path = Source?.Path ?? string.Empty;
            return path[(path.LastIndexOf(PathSeparator) + 1)..];
        }
    }

    /// <summary>The file name without its extension, which the header trims with an ellipsis before it touches the extension.</summary>
    public string PathStem => PathName[..ExtensionStart(PathName)];

    /// <summary>The extension with its dot, or nothing for a name without one; a dot file or a long tail is not an extension.</summary>
    public string PathExtension => PathName[ExtensionStart(PathName)..];

    public string RenamedFromText => Source?.OldPath is { } old ? old + ArrowText : string.Empty;

    public string PathToolTip => Source?.Path ?? string.Empty;

    private static int ExtensionStart(string name)
    {
        int dot = name.LastIndexOf(ExtensionSeparator);
        return dot > 0 && name.Length - dot <= MaxExtensionLength ? dot : name.Length;
    }

    public bool IsLfsFile => LfsMark?.IsTracked == true || Source?.IsLfsPointer == true;

    public bool HasLfsLock => LfsMark?.IsLocked == true;

    public bool IsLfsLockMine => LfsMark?.IsLockedByMe == true;

    public string LfsLockToolTip => LfsMark?.LockOwner is { } owner ? (IsLfsLockMine ? "Locked by you" : $"Locked by {owner}") : string.Empty;

    partial void OnLfsMarkChanged(LfsMark? value)
    {
        OnPropertyChanged(nameof(IsLfsFile));
        OnPropertyChanged(nameof(HasLfsLock));
        OnPropertyChanged(nameof(IsLfsLockMine));
        OnPropertyChanged(nameof(LfsLockToolTip));
    }

    private static (string Title, string Detail) MessageOfCore(DiffViewState state, DiffFile? file, string? error, DiffOptions options, int changedLines, int added, int removed)
    {
        return state switch
        {
            DiffViewState.Failed => ("The diff could not be loaded", error ?? string.Empty),
            DiffViewState.LfsMissing => ("Git LFS content is not available", "The file is stored in Git LFS and its content is not on this machine. Run git lfs fetch to download it."),
            DiffViewState.Binary or DiffViewState.Image => BinaryMessage(file),
            DiffViewState.Gated => ("This diff is large", $"{changedLines:N0} changed lines (+{added:N0} −{removed:N0}). Showing it can take a while."),
            DiffViewState.NoChanges => NoChangesMessage(file, options),
            _ => (string.Empty, string.Empty),
        };
    }

    private (string Title, string Detail) MessageOf(DiffViewState state)
    {
        return MessageOfCore(state, Source, ErrorMessage, Options, addedCount + removedCount, addedCount, removedCount);
    }

    private static (string Title, string Detail) BinaryMessage(DiffFile? file)
    {
        if (file is null)
        {
            return (string.Empty, string.Empty);
        }

        string detail = file.Status switch
        {
            DiffFileChangeStatus.Added => $"Size {DiffSizeText.Format(file.NewSize)}",
            DiffFileChangeStatus.Deleted => $"Was {DiffSizeText.Format(file.OldSize)}",
            _ => $"Size {DiffSizeText.Format(file.OldSize)} → {DiffSizeText.Format(file.NewSize)}",
        };

        return ("Binary file changed", detail);
    }

    private static (string Title, string Detail) NoChangesMessage(DiffFile? file, DiffOptions options)
    {
        if (file is { IsModeChanged: true })
        {
            return ("Only the file mode changed", $"{file.OldMode} → {file.NewMode}");
        }

        if (options.Whitespace != DiffWhitespaceMode.Show)
        {
            return ("Only whitespace changed", "Turn off the whitespace option to see the changes.");
        }

        return ("No content changes", "File mode or line endings may differ.");
    }
}
