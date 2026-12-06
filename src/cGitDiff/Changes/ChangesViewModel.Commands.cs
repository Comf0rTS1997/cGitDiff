using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Conflict;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

public sealed partial class ChangesViewModel
{
    /// <summary>A click on a file row: ctrl toggles it, shift extends from the anchor, a plain click selects only it.</summary>
    public void SelectItem(ChangesFileItem item, bool ctrl, bool shift)
    {
        if (shift)
        {
            Selection.ExtendTo(item);
        }
        else if (ctrl)
        {
            Selection.Toggle(item);
        }
        else
        {
            Selection.Click(item);
        }
    }

    /// <summary>Keys of the file list: arrows and F8 move, Space toggles staging, Enter opens, Esc clears, Ctrl+A selects all; false when the key is not one of these.</summary>
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        // Ctrl+Enter commits and Ctrl+Shift+A stages all through window gestures, so only plain Ctrl+A is the list's own chord.
        if (modifiers.HasFlag(ModifierKeys.Control) || modifiers.HasFlag(ModifierKeys.Alt))
        {
            return SelectAllIfPlainCtrlA(key, modifiers);
        }

        bool shift = modifiers.HasFlag(ModifierKeys.Shift);

        switch (key)
        {
            case Key.Up:
                Selection.Move(-1, shift);
                return true;
            case Key.Down:
                Selection.Move(1, shift);
                return true;
            case Key.F8:
                Selection.Move(shift ? -1 : 1, false);
                return true;
            case Key.Space:
                ToggleStageSelectionCommand.Execute(null);
                return true;
            case Key.Enter:
                (PrimaryIsConflict ? OpenPrimaryConflictCommand : (ICommand)FocusDiffCommand).Execute(null);
                return true;
            case Key.Escape:
                Selection.CollapseToPrimary();
                return true;
            default:
                return false;
        }
    }

    private bool SelectAllIfPlainCtrlA(Key key, ModifierKeys modifiers)
    {
        if (key != Key.A || modifiers != ModifierKeys.Control)
        {
            return false;
        }

        Selection.SelectAll();
        return true;
    }

    /// <summary>The right-click menu of a row; a row outside the selection becomes the selection first.</summary>
    public IReadOnlyList<MenuItemModel> BuildFileMenu(ChangesFileItem item)
    {
        if (!item.IsSelected)
        {
            Selection.Click(item);
        }

        return menus.BuildFileMenu(item, Selection.SelectedItems);
    }

    public IReadOnlyList<MenuItemModel> BuildGroupMenu(ChangesGroupKind group)
    {
        return menus.BuildGroupMenu(group, Counts);
    }

    [RelayCommand]
    private void ShowList()
    {
        ShowAsTree = false;
    }

    [RelayCommand]
    private void ShowTree()
    {
        ShowAsTree = true;
    }

    [RelayCommand]
    private void FocusDiff()
    {
        RaiseDiffFocusRequested();
    }

    [RelayCommand]
    private void ToggleFolder(ChangesFolderItem? folder)
    {
        if (folder is null)
        {
            return;
        }

        if (!collapsedFolders.Remove(folder.Key))
        {
            collapsedFolders.Add(folder.Key);
        }

        RebuildForInput();
    }

    /// <summary>The hover button of a row: stages an unstaged file, unstages a staged one, opens a conflict.</summary>
    [RelayCommand]
    private Task ToggleStageAsync(ChangesFileItem? item)
    {
        return item is null ? Task.CompletedTask : ToggleStageOfAsync([item]);
    }

    /// <summary>Space: stages the selected unstaged files, or unstages the selected staged ones when none is unstaged.</summary>
    [RelayCommand]
    private Task ToggleStageSelectionAsync()
    {
        return ToggleStageOfAsync(Selection.SelectedItems);
    }

    /// <summary>Double click and Enter: a conflict opens the resolver, any other file toggles staging.</summary>
    [RelayCommand]
    private Task ActivateItemAsync(ChangesFileItem? item)
    {
        return item is null ? Task.CompletedTask : item.IsConflict ? OpenConflictAsync(item) : ToggleStageOfAsync([item]);
    }

    [RelayCommand]
    private Task OpenPrimaryConflictAsync()
    {
        return Selection.Primary is { IsConflict: true } primary ? OpenConflictAsync(primary) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task ShowHistoryAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.History, null);
    }

    [RelayCommand]
    private Task OpenConflictsAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Conflict, new ConflictPageRequest(null));
    }

    [RelayCommand]
    private void ClearFilter()
    {
        Filter = string.Empty;
    }

    [RelayCommand]
    private Task StageGroupAsync(ChangesGroupKind group)
    {
        return group == ChangesGroupKind.Staged ? operations.UnstageAllAsync() : operations.StageAllAsync();
    }

    private Task OpenConflictAsync(ChangesFileItem item)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Conflict, new ConflictPageRequest(item.Path));
    }

    private async Task ToggleStageOfAsync(IReadOnlyList<ChangesFileItem> files)
    {
        List<StatusEntry> unstaged = [.. files.Where(file => file.Group == ChangesGroupKind.Unstaged).Select(file => file.Entry)];
        List<StatusEntry> staged = [.. files.Where(file => file.Group == ChangesGroupKind.Staged).Select(file => file.Entry)];

        if (unstaged.Count > 0)
        {
            await operations.StageAsync(unstaged);
        }
        else if (staged.Count > 0)
        {
            await operations.UnstageAsync(staged);
        }
        else if (files.Count == 1 && files[0].IsConflict)
        {
            await OpenConflictAsync(files[0]);
        }
    }
}
