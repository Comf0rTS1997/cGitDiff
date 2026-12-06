using cGitDiff.Core.Repo;
using cGitDiff.Core.Submodule;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Submodule;

/// <summary>Open, initialize and update submodules from the main menu or the palette; one per window.</summary>
public sealed class SubmoduleActions
{
    private const string OpenTitle = "Open a submodule";
    private const string OpenText = "Open";

    private readonly IWorkspace workspace;
    private readonly ISubmoduleService submodules;
    private readonly SubmoduleCatalog catalog;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IWindowingService windows;

    public SubmoduleActions(
        IWorkspace workspace,
        ISubmoduleService submodules,
        SubmoduleCatalog catalog,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts,
        IWindowingService windows)
    {
        this.workspace = workspace;
        this.submodules = submodules;
        this.catalog = catalog;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.windows = windows;
    }

    public bool HasSubmodules => workspace.Repo is not null && catalog.Current.Count > 0;

    /// <summary>Switches this window to the submodule, which is a repository of its own.</summary>
    public async Task OpenAsync(SubmoduleInfo submodule)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        if (!submodule.IsInitialized)
        {
            toasts.Warning($"{submodule.RelativePath} is not initialized yet. Initialize it first.");
            return;
        }

        await windows.FocusWorktreeAsync(workspace, submodule.FullPathIn(repo));
    }

    /// <summary>Updates one submodule, or every one when none is given; initialize also clones the ones that were never set up.</summary>
    public async Task UpdateAsync(SubmoduleInfo? submodule, bool initialize)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var label = submodule is null ? "Update the submodules" : $"Update {submodule.RelativePath}";
        var request = new OperationRequest<bool>(
            label,
            async (progress, cancellationToken) =>
            {
                await submodules.UpdateAsync(repo, submodule?.RelativePath, initialize, progress, cancellationToken);
                return true;
            },
            RepoChangeFlags.All);
        var result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            toasts.Success(submodule is null ? "Updated the submodules." : $"Updated {submodule.RelativePath}.");
        }

        await catalog.RefreshAsync();
    }

    public async Task OpenPromptedAsync()
    {
        var openable = catalog.Current.Where(submodule => submodule.IsInitialized).ToList();

        if (openable.Count == 0)
        {
            toasts.Info("No submodule is initialized in this repository.");
            return;
        }

        var choices = openable.Select(submodule => new DialogChoice(submodule.RelativePath, submodule.Url)).ToList();
        var picked = await dialogs.ChooseAsync(new ChoiceDialogRequest(OpenTitle, null, choices, 0, OpenText));

        if (picked is { } index)
        {
            await OpenAsync(openable[index]);
        }
    }
}
