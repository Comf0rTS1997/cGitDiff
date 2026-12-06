using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;

namespace cGitDiff.Changes;

/// <summary>One file row; a file that is both staged and unstaged appears once in each group.</summary>
public sealed partial class ChangesFileItem : ChangesListItem
{
    private const string KeySeparator = "|";
    private const string RenameArrow = " → ";
    private const char PathSeparator = '/';
    private const string FolderSuffix = "/";
    private const string LockedByYou = "Locked by you";
    private const string LockedByFormat = "Locked by {0}";
    private const string LfsToolTipText = "Stored with Git LFS";
    private const string StageToolTip = "Stage (Space)";
    private const string UnstageToolTip = "Unstage (Space)";

    public ChangesFileItem(ChangesGroupKind group, StatusEntry entry, int depth, LfsMark? lfs)
    {
        Group = group;
        Entry = entry;
        Key = KeyOf(group, entry.Path);
        RowKey = "F|" + Key;
        Depth = depth;
        Lfs = lfs;
        StatusKind = ChangesStatusGlyph.KindOf(group, entry);
        Glyph = ChangesStatusGlyph.LetterOf(StatusKind);
        RenamedFrom = group == ChangesGroupKind.Staged && entry.OriginalPath is not null ? entry.OriginalPath : null;
        string trimmed = entry.Path.TrimEnd(PathSeparator);
        int slash = trimmed.LastIndexOf(PathSeparator);
        FileName = (slash < 0 ? trimmed : trimmed[(slash + 1)..]) + (entry.Path.EndsWith(PathSeparator) ? FolderSuffix : string.Empty);
        Directory = slash < 0 ? string.Empty : trimmed[..slash];
    }

    public ChangesGroupKind Group { get; }

    public StatusEntry Entry { get; }

    public int Depth { get; }

    public LfsMark? Lfs { get; private set; }

    public ChangesStatusKind StatusKind { get; }

    public string Glyph { get; }

    public string? RenamedFrom { get; }

    public string Path => Entry.Path;

    public string FileName { get; }

    public string Directory { get; }

    public override double IndentWidth => Depth * IndentStep;

    public override string RowKey { get; }

    public override bool HasSameContent(ChangesListItem other)
    {
        return other is ChangesFileItem file && Equals(file.Entry, Entry) && file.Depth == Depth && Equals(file.Lfs, Lfs);
    }

    public bool ShowsDirectory => Depth == 0 && !IsRename && Directory.Length > 0;

    public string ToggleToolTip => IsStagedSide ? UnstageToolTip : StageToolTip;

    public string Key { get; }

    public bool IsRename => RenamedFrom is not null;

    public string RenameText => RenamedFrom is null ? string.Empty : RenamedFrom + RenameArrow + Entry.Path;

    public string ToolTipText => IsRename ? RenameText : Entry.Path;

    public bool IsConflict => Group == ChangesGroupKind.Conflicts;

    public bool IsStagedSide => Group == ChangesGroupKind.Staged;

    public bool CanToggleStage => Group != ChangesGroupKind.Conflicts;

    public bool ShowsStageButton => CanToggleStage && !IsStagedSide;

    public bool ShowsUnstageButton => CanToggleStage && IsStagedSide;

    public bool IsLfs => Lfs?.IsTracked == true;

    public bool IsLocked => Lfs?.IsLocked == true;

    public bool IsLockedByMe => Lfs?.IsLockedByMe == true;

    public string LockToolTip => Lfs is { IsLocked: true } mark ? (mark.IsLockedByMe ? LockedByYou : string.Format(LockedByFormat, mark.LockOwner)) : string.Empty;

    public string LfsToolTip => LfsToolTipText;

    /// <summary>Sets the LFS badge and lock of a row that is already on screen.</summary>
    public void ApplyLfs(LfsMark? mark)
    {
        if (Equals(Lfs, mark))
        {
            return;
        }

        Lfs = mark;
        OnPropertyChanged(nameof(Lfs));
        OnPropertyChanged(nameof(IsLfs));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(IsLockedByMe));
        OnPropertyChanged(nameof(LockToolTip));
    }

    public static string KeyOf(ChangesGroupKind group, string path)
    {
        return group + KeySeparator + path;
    }
}
