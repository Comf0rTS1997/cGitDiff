using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Merge;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.History;

/// <summary>Puts the History commands in the palette; they act on the History page while it is the one showing.</summary>
public sealed class HistoryPaletteSource : IPaletteCommandSource
{
    private const string Category = "History";

    private readonly IWorkspaceNavigator navigator;
    private readonly HistoryCommitActions actions;

    public HistoryPaletteSource(IWorkspaceNavigator navigator, HistoryCommitActions actions)
    {
        this.navigator = navigator;
        this.actions = actions;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            ViewCommand("history.goto", "Go to commit…", SymbolRegular.ArrowRight24, model => model.PromptGoToCommitAsync()),
            ViewCommand("history.view.global", "Show the Global view", SymbolRegular.Globe24, model => Run(() => model.SetViewCommand.Execute(HistoryViewKind.Global))),
            GlobalCommand("history.global.replay", "Replay the Global history", SymbolRegular.Play24, global => global.Replay.ToggleCommand.Execute(null)),
            ViewCommand("history.view.graph", "Show the Graph view", SymbolRegular.TextBulletListLtr24, model => Run(() => model.SetViewCommand.Execute(HistoryViewKind.Graph))),
            ViewCommand("history.scope.branch", "Show the current branch history", SymbolRegular.BranchFork24, model => Run(() => model.SetScopeCommand.Execute(HistoryScopeKind.CurrentBranch))),
            ViewCommand("history.scope.all", "Show all refs in the history", SymbolRegular.BranchFork24, model => Run(() => model.SetScopeCommand.Execute(HistoryScopeKind.AllRefs))),
            ViewCommand("history.refresh", "Refresh the history", SymbolRegular.ArrowSync24, model => model.ReloadAsync()),
            CommitCommand("history.commit.checkout", "Checkout the selected commit", SymbolRegular.CircleLine24, target => actions.CheckoutAsync(target)),
            CommitCommand("history.commit.cherrypick", "Cherry-pick the selected commit", SymbolRegular.ArrowFlowUpRight24, target => actions.CherryPickAsync(target)),
            CommitCommand("history.commit.revert", "Revert the selected commit", SymbolRegular.ArrowUndo24, target => actions.RevertAsync(target)),
            CommitCommand("history.commit.reset.soft", "Reset the branch to the selected commit (soft)", SymbolRegular.ArrowReset24, target => actions.ResetAsync(target, MergeResetMode.Soft)),
            CommitCommand("history.commit.reset.mixed", "Reset the branch to the selected commit (mixed)", SymbolRegular.ArrowReset24, target => actions.ResetAsync(target, MergeResetMode.Mixed)),
            CommitCommand("history.commit.reset.hard", "Reset the branch to the selected commit (hard)", SymbolRegular.Warning24, target => actions.ResetAsync(target, MergeResetMode.Hard)),
            CommitCommand("history.commit.rebase", "Rebase the current branch onto the selected commit", SymbolRegular.ArrowSplit24, target => actions.RebaseOntoAsync(target)),
            CommitCommand("history.commit.tag", "Create a tag at the selected commit", SymbolRegular.Tag24, target => actions.CreateTagAsync(target)),
            CommitCommand("history.commit.copysha", "Copy the id of the selected commit", SymbolRegular.Copy24, target => Run(() => actions.CopySha(target))),
            CommitCommand("history.commit.remote", "Open the selected commit on the remote", SymbolRegular.Open24, target => Run(() => actions.OpenOnRemote(target))),
        ];
    }

    private PaletteCommand ViewCommand(string id, string title, SymbolRegular icon, Func<HistoryViewModel, Task> run)
    {
        ICommand command = new AsyncRelayCommand(async () =>
        {
            if (navigator.CurrentPage is HistoryViewModel model)
            {
                await run(model);
            }
        });

        return new PaletteCommand(id, title, Category, command, IsBisectSafe: true) { Icon = icon, IsAvailable = () => navigator.CurrentPage is HistoryViewModel };
    }

    private PaletteCommand GlobalCommand(string id, string title, SymbolRegular icon, Action<HistoryGlobalViewModel> run)
    {
        ICommand command = new RelayCommand(() =>
        {
            if (CurrentGlobal() is { } global)
            {
                run(global);
            }
        });

        return new PaletteCommand(id, title, Category, command, IsBisectSafe: true)
        {
            Icon = icon,
            IsAvailable = () => CurrentGlobal() is { } global && global.Replay.ToggleCommand.CanExecute(null),
        };
    }

    private HistoryGlobalViewModel? CurrentGlobal()
    {
        return navigator.CurrentPage is HistoryViewModel { IsGlobalViewChosen: true, GlobalContent: HistoryGlobalViewModel global } ? global : null;
    }

    private PaletteCommand CommitCommand(string id, string title, SymbolRegular icon, Func<HistoryCommitTarget, Task> run)
    {
        ICommand command = new AsyncRelayCommand(async () =>
        {
            if (navigator.CurrentPage is HistoryViewModel { } model && model.SelectedTarget() is { } target)
            {
                await run(target);
            }
        });

        return new PaletteCommand(id, title, Category, command, IsBisectSafe: false)
        {
            Icon = icon,
            IsAvailable = () => navigator.CurrentPage is HistoryViewModel model && model.SelectedTarget() is not null,
        };
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
