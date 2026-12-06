using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Conflict;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Conflict;

/// <summary>The palette entries of the conflict page: open it, take a side, keep or delete a file, run the merge tool, find; each acts on the file selected there and opens the page first when it is not showing.</summary>
public sealed class ConflictPaletteCommands : IPaletteCommandSource
{
    public const string ResolveId = "conflict.resolve";
    public const string TakeOursId = "conflict.takeOurs";
    public const string TakeTheirsId = "conflict.takeTheirs";
    public const string KeepId = "conflict.keep";
    public const string DeleteId = "conflict.delete";
    public const string MergeToolId = "conflict.mergetool";
    public const string FindId = "conflict.find";

    private const string Category = "Merge";

    private readonly IWorkspaceNavigator navigator;
    private readonly IWorkspace workspace;
    private readonly IShellRepoMonitor monitor;

    public ConflictPaletteCommands(IWorkspaceNavigator navigator, IWorkspace workspace, IShellRepoMonitor monitor)
    {
        this.navigator = navigator;
        this.workspace = workspace;
        this.monitor = monitor;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(ResolveId, "Resolve conflicts", Category, new AsyncRelayCommand(OpenAsync), false)
            {
                Icon = SymbolRegular.BranchCompare24,
                IsAvailable = () => workspace.Repo is not null,
            },
            OnPage(TakeOursId, "Conflict: take ours (whole file)", SymbolRegular.ArrowCircleLeft24, page => page.TakeFileCommand.ExecuteAsync(ConflictSide.Ours)),
            OnPage(TakeTheirsId, "Conflict: take theirs (whole file)", SymbolRegular.ArrowCircleRight24, page => page.TakeFileCommand.ExecuteAsync(ConflictSide.Theirs)),
            OnPage(KeepId, "Conflict: keep the file", SymbolRegular.Checkmark24, page => page.KeepFileCommand.ExecuteAsync(null)),
            OnPage(DeleteId, "Conflict: delete the file", SymbolRegular.Delete24, page => page.DeleteFileCommand.ExecuteAsync(null)),
            OnPage(MergeToolId, "Conflict: open the merge tool", SymbolRegular.Open24, page => page.OpenMergeToolCommand.ExecuteAsync(null)),
            new PaletteCommand(FindId, "Conflict: find in the panes", Category, new AsyncRelayCommand(FindAsync), false)
            {
                Icon = SymbolRegular.Search24,
                IsAvailable = () => workspace.Repo is not null && monitor.Current.HasConflicts,
            },
        ];
    }

    private PaletteCommand OnPage(string id, string title, SymbolRegular icon, Func<ConflictViewModel, Task> action)
    {
        return new PaletteCommand(id, title, Category, new AsyncRelayCommand(() => RunOnPageAsync(action)), false)
        {
            Icon = icon,
            IsAvailable = () => workspace.Repo is not null && monitor.Current.HasConflicts,
        };
    }

    private Task OpenAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Conflict, new ConflictPageRequest(null));
    }

    private Task FindAsync()
    {
        return RunOnPageAsync(page =>
        {
            page.RequestFind();
            return Task.CompletedTask;
        });
    }

    private async Task RunOnPageAsync(Func<ConflictViewModel, Task> action)
    {
        if (navigator.CurrentPage is not ConflictViewModel)
        {
            await OpenAsync();
        }

        if (navigator.CurrentPage is ConflictViewModel page)
        {
            await page.WhenLoadedAsync();
            await action(page);
        }
    }
}
