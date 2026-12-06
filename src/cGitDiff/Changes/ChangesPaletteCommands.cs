using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Changes;

/// <summary>The Changes commands of the palette; their shortcuts are declared here once and bound by the shell.</summary>
public sealed class ChangesPaletteCommands : IPaletteCommandSource
{
    private const string Category = "Changes";
    private const string StageAllId = "changes.stage-all";
    private const string UnstageAllId = "changes.unstage-all";
    private const string CommitId = "changes.commit";
    private const string AmendId = "changes.amend";
    private const string StashAllId = "changes.stash-all";
    private const string DiscardAllId = "changes.discard-all";
    private const string CleanId = "changes.clean-untracked";

    private readonly IWorkspace workspace;
    private readonly ChangesOperations operations;
    private readonly ChangesCommandHub hub;
    private readonly AsyncRelayCommand commitCommand;
    private readonly AsyncRelayCommand amendCommand;

    public ChangesPaletteCommands(IWorkspace workspace, ChangesOperations operations, ChangesCommandHub hub)
    {
        this.workspace = workspace;
        this.operations = operations;
        this.hub = hub;
        commitCommand = new AsyncRelayCommand(CommitAsync, CanCommit);
        amendCommand = new AsyncRelayCommand(AmendAsync, () => hub.Active is not null);
        hub.Changed += (_, _) =>
        {
            commitCommand.NotifyCanExecuteChanged();
            amendCommand.NotifyCanExecuteChanged();
        };
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(StageAllId, "Stage all", SymbolRegular.Add24, new AsyncRelayCommand(operations.StageAllAsync), HasRepo) with
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.StageAll),
            },
            Command(UnstageAllId, "Unstage all", SymbolRegular.Subtract24, new AsyncRelayCommand(operations.UnstageAllAsync), HasRepo),
            Command(CommitId, "Commit", SymbolRegular.Checkmark24, commitCommand, () => hub.Active is not null) with
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Commit),
            },
            Command(AmendId, "Amend last commit", SymbolRegular.Edit24, amendCommand, () => hub.Active is not null),
            Command(StashAllId, "Stash all changes", SymbolRegular.Archive24, new AsyncRelayCommand(operations.StashAllAsync), HasRepo),
            Command(DiscardAllId, "Discard all unstaged changes\u2026", SymbolRegular.ArrowUndo24, new AsyncRelayCommand(operations.DiscardAllUnstagedAsync), HasRepo),
            Command(CleanId, "Clean untracked files\u2026", SymbolRegular.Delete24, new AsyncRelayCommand(operations.CleanUntrackedAsync), HasRepo),
        ];
    }

    private static PaletteCommand Command(string id, string title, SymbolRegular icon, ICommand command, Func<bool> isAvailable)
    {
        return new PaletteCommand(id, title, Category, command, false) { Icon = icon, IsAvailable = isAvailable };
    }

    private bool HasRepo()
    {
        return workspace.Repo is not null;
    }

    private bool CanCommit()
    {
        return hub.Active is { CanCommit: true };
    }

    private Task CommitAsync()
    {
        return hub.Active is { } commit ? commit.CommitCommand.ExecuteAsync(null) : Task.CompletedTask;
    }

    private Task AmendAsync()
    {
        return hub.Active is { } commit ? commit.ToggleAmendCommand.ExecuteAsync(null) : Task.CompletedTask;
    }
}
