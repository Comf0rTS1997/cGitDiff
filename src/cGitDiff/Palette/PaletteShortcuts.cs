using System.Windows.Input;

namespace cGitDiff.Palette;

/// <summary>Every shortcut a label shows, declared once; a label reads its text here and the registry refuses a palette gesture that differs.</summary>
public static class PaletteShortcuts
{
    private static readonly IReadOnlyDictionary<PaletteShortcut, ShortcutKeys> keys = new Dictionary<PaletteShortcut, ShortcutKeys>
    {
        [PaletteShortcut.ShowChanges] = new("shell.showChanges", Key.D1, ModifierKeys.Control),
        [PaletteShortcut.ShowHistory] = new("shell.showHistory", Key.D2, ModifierKeys.Control),
        [PaletteShortcut.Fetch] = new("shell.fetch", Key.F, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.Pull] = new("shell.pull", Key.L, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.Push] = new("shell.push", Key.U, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.Back] = new("shell.back", Key.Left, ModifierKeys.Alt),
        [PaletteShortcut.Forward] = new("shell.forward", Key.Right, ModifierKeys.Alt),
        [PaletteShortcut.Refresh] = new("shell.refresh", Key.F5, ModifierKeys.None),
        [PaletteShortcut.GitLog] = new("shell.gitLog", Key.OemTilde, ModifierKeys.Control),
        [PaletteShortcut.Menu] = new("shell.menu", Key.R, ModifierKeys.Alt),
        [PaletteShortcut.Settings] = new("shell.settings", Key.OemComma, ModifierKeys.Control),
        [PaletteShortcut.OpenRepository] = new("shell.openRepository", Key.O, ModifierKeys.Control),
        [PaletteShortcut.Palette] = new("palette.goTo", Key.P, ModifierKeys.Control),
        [PaletteShortcut.PaletteCommands] = new("palette.commands", Key.P, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.BlameFile] = new("blame.file", Key.B, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.NewBranch] = new("branch.new", Key.N, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.BranchPicker] = new("branch.picker", Key.B, ModifierKeys.Alt),
        [PaletteShortcut.WorktreePicker] = new("worktree.picker", Key.W, ModifierKeys.Alt),
        [PaletteShortcut.StageAll] = new("changes.stage-all", Key.A, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.Commit] = new("changes.commit", Key.Enter, ModifierKeys.Control),
        [PaletteShortcut.ToggleDiffMode] = new("diff.toggleLayout", Key.D, ModifierKeys.Control | ModifierKeys.Shift),
        [PaletteShortcut.UndoLastOperation] = new("reflog.undo", Key.Z, ModifierKeys.Control),
        [PaletteShortcut.NextChange] = new(null, Key.F7, ModifierKeys.None),
        [PaletteShortcut.PreviousChange] = new(null, Key.F7, ModifierKeys.Shift),
        [PaletteShortcut.ClearSelection] = new(null, Key.Escape, ModifierKeys.None),
        [PaletteShortcut.ToggleStage] = new(null, Key.Space, ModifierKeys.None),
        [PaletteShortcut.NextMatch] = new(null, Key.Enter, ModifierKeys.None),
        [PaletteShortcut.PreviousMatch] = new(null, Key.Enter, ModifierKeys.Shift),
    };

    /// <summary>The gesture to bind; only a shortcut the window can bind has one, so keys such as Space or Esc throw.</summary>
    public static KeyGesture Gesture(PaletteShortcut shortcut)
    {
        var entry = keys[shortcut];
        return new KeyGesture(entry.Key, entry.Modifiers);
    }

    public static string Text(PaletteShortcut shortcut)
    {
        var entry = keys[shortcut];
        return PaletteGestureText.Format(entry.Key, entry.Modifiers);
    }

    /// <summary>A tooltip of the form "Back (Alt+Left)".</summary>
    public static string ToolTip(string text, PaletteShortcut shortcut)
    {
        return $"{text} ({Text(shortcut)})";
    }

    /// <summary>True when a palette command or a view already answers this combination.</summary>
    public static bool IsDeclared(Key key, ModifierKeys modifiers)
    {
        return keys.Values.Any(entry => entry.Key == key && entry.Modifiers == modifiers);
    }

    /// <summary>The palette command that declares this shortcut, or null for a key a view handles itself.</summary>
    public static string? CommandId(PaletteShortcut shortcut)
    {
        return keys[shortcut].CommandId;
    }

    /// <summary>The palette command ids whose declared gesture is not the one the labels show, as "id: declared / shown" lines.</summary>
    public static IReadOnlyList<string> Mismatches(IEnumerable<PaletteCommand> commands)
    {
        var byId = keys.Values.Where(entry => entry.CommandId is not null).ToDictionary(entry => entry.CommandId!, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var command in commands)
        {
            if (!byId.TryGetValue(command.Id, out var shown))
            {
                continue;
            }

            if (command.Gesture is { } declared && (declared.Key != shown.Key || declared.Modifiers != shown.Modifiers))
            {
                problems.Add($"{command.Id}: {PaletteGestureText.Format(declared)} / {PaletteGestureText.Format(shown.Key, shown.Modifiers)}");
            }
        }

        return problems;
    }

    private sealed record ShortcutKeys(string? CommandId, Key Key, ModifierKeys Modifiers);
}
