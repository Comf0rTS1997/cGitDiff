using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Palette;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.Diff;

/// <summary>The palette commands of the diff view and its one window shortcut; F7, S and U are handled by the focused DiffView itself.</summary>
public sealed class DiffPaletteCommands : IPaletteCommandSource
{
    private const string Category = "Diff";

    private readonly ISettingsStore settings;
    private readonly DiffActiveView active;
    private readonly IToastService toasts;

    public DiffPaletteCommands(ISettingsStore settings, DiffActiveView active, IToastService toasts)
    {
        this.settings = settings;
        this.active = active;
        this.toasts = toasts;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand("diff.toggleLayout", "Toggle inline or split diff", Category, new RelayCommand(ToggleLayout), true)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.ToggleDiffMode),
                Icon = SymbolRegular.SplitVertical24,
            },
            OnActive("diff.nextChange", "Next change", vm => vm.NextChangeCommand, true, SymbolRegular.ArrowDown24, HasFile),
            OnActive("diff.previousChange", "Previous change", vm => vm.PreviousChangeCommand, true, SymbolRegular.ArrowUp24, HasFile),
            OnActive("diff.toggleWholeFile", "Show the whole file or collapse its unchanged regions", vm => vm.ToggleWholeFileCommand, true, SymbolRegular.ArrowMaximizeVertical24, vm => vm.CanReload),
            OnActive("diff.find", "Find in the diff text", vm => vm.FindCommand, true, SymbolRegular.Search24, HasFile),
            OnActive("diff.stageLines", "Stage selected lines", vm => vm.StageSelectedLinesCommand, false, SymbolRegular.Add24, vm => vm.CanStageSelection),
            OnActive("diff.unstageLines", "Unstage selected lines", vm => vm.UnstageSelectedLinesCommand, false, SymbolRegular.Subtract24, vm => vm.CanUnstageSelection),
            OnActive("diff.discardLines", "Discard selected lines", vm => vm.DiscardSelectedLinesCommand, false, SymbolRegular.ArrowUndo24, vm => vm.CanDiscardSelection),
            OnCaretHunk("diff.stageHunk", "Stage hunk", DiffStagingAction.Stage, vm => vm.StageCaretHunkCommand, SymbolRegular.Add24),
            OnCaretHunk("diff.unstageHunk", "Unstage hunk", DiffStagingAction.Unstage, vm => vm.UnstageCaretHunkCommand, SymbolRegular.Subtract24),
            OnCaretHunk("diff.discardHunk", "Discard hunk", DiffStagingAction.Discard, vm => vm.DiscardCaretHunkCommand, SymbolRegular.ArrowUndo24),
            OnActive("diff.copyPatch", "Copy patch of the shown file", vm => vm.CopyPatchCommand, true, SymbolRegular.Copy24, HasFile),
            OnActive("diff.savePatch", "Save patch of the shown file", vm => vm.SavePatchCommand, true, SymbolRegular.Save24, HasFile),
            OnActive("diff.openFile", "Open the shown file", vm => vm.OpenFileCommand, true, SymbolRegular.Open24, HasFile),
            OnActive("diff.externalTool", "Open the shown file in the external diff tool", vm => vm.OpenExternalToolCommand, true, SymbolRegular.WindowNew24, HasFile),
        ];
    }

    private static bool HasFile(DiffViewModel viewModel)
    {
        return viewModel.HasFile;
    }

    // The command stays out of the palette until the diff touched last can do it, and has no gesture: F7, S, U and Ctrl+F are local keys of the focused diff.
    private PaletteCommand OnActive(string id, string title, Func<DiffViewModel, ICommand> pick, bool isBisectSafe, SymbolRegular icon, Func<DiffViewModel, bool> isAvailable)
    {
        var command = new RelayCommand(() => Run(pick), () => active.Current is not null);
        return new PaletteCommand(id, title, Category, command, isBisectSafe)
        {
            Icon = icon,
            IsAvailable = () => active.Current is { } current && isAvailable(current),
        };
    }

    // Always listed, because the palette cannot show a command greyed out; running it where it cannot act says why in a toast instead.
    private PaletteCommand OnCaretHunk(string id, string title, DiffStagingAction action, Func<DiffViewModel, ICommand> pick, SymbolRegular icon)
    {
        return new PaletteCommand(id, title, Category, new RelayCommand(() => RunOnCaretHunk(title, action, pick)), false) { Icon = icon };
    }

    private void RunOnCaretHunk(string title, DiffStagingAction action, Func<DiffViewModel, ICommand> pick)
    {
        string? reason = active.Current is { } current ? current.HunkActionBlockedReason(action) : DiffViewModel.NoDiffReason;

        if (reason is not null)
        {
            toasts.Info($"{title} is unavailable. {reason}");
            return;
        }

        Run(pick);
    }

    private void Run(Func<DiffViewModel, ICommand> pick)
    {
        if (active.Current is { } current && pick(current) is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private void ToggleLayout()
    {
        settings.Update<DiffSettings>(current => current with { Mode = current.Mode == DiffViewMode.Inline ? DiffViewMode.Split : DiffViewMode.Inline });
    }
}
