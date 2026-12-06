using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Changes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.RepoSettings;
using cGitDiff.Shell;
using cGitDiff.Stash;
using cGitDiff.Worktree;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>Palette commands that pick a ref, stash, worktree, remote, file or operation in progress and then offer the same actions its menu offers.</summary>
public sealed class PaletteOperationCommands : IPaletteCommandSource
{
    private const string Category = "Operations";
    private const string RefActionsId = "ref.actions";
    private const string StashActionsId = "stash.actions";
    private const string WorktreeActionsId = "worktree.actions";
    private const string RemoteActionsId = "remote.actions";
    private const string FileActionsId = "changes.file-actions";
    private const string StateActionsId = "state.actions";
    private const string StashStagedId = "changes.stash-staged";
    private const string StashKeepIndexId = "changes.stash-keep-index";
    private const string LocalPrefix = "Branch ";
    private const string RemotePrefix = "Remote branch ";
    private const string TagPrefix = "Tag ";
    private const string StagedPrefix = "Staged: ";
    private const string UnstagedPrefix = "Unstaged: ";
    private const string ConflictPrefix = "Conflict: ";
    private const string CurrentSuffix = " (this window)";

    private static readonly string[] RemoteActionLabels = ["Edit URL…", "Rename…", "Prune stale branches", "Remove…"];

    private readonly IWorkspace workspace;
    private readonly PaletteMenuChooser chooser;
    private readonly IRepoRefService refs;
    private readonly IReadOnlyList<IMenuRefContributor> refContributors;
    private readonly IStashService stashes;
    private readonly StashActions stashActions;
    private readonly WorktreeActivityMonitor worktrees;
    private readonly WorktreeActions worktreeActions;
    private readonly IRepoSettingsRemoteService remotes;
    private readonly RepoSettingsRemoteActions remoteActions;
    private readonly IStatusService status;
    private readonly ChangesMenuFactory fileMenus;
    private readonly ChangesOperations operations;
    private readonly IReadOnlyList<IShellStateBarSource> stateSources;

    public PaletteOperationCommands(
        IWorkspace workspace,
        PaletteMenuChooser chooser,
        IRepoRefService refs,
        IEnumerable<IMenuRefContributor> refContributors,
        IStashService stashes,
        StashActions stashActions,
        WorktreeActivityMonitor worktrees,
        WorktreeActions worktreeActions,
        IRepoSettingsRemoteService remotes,
        RepoSettingsRemoteActions remoteActions,
        IStatusService status,
        ChangesMenuFactory fileMenus,
        ChangesOperations operations,
        IEnumerable<IShellStateBarSource> stateSources)
    {
        this.workspace = workspace;
        this.chooser = chooser;
        this.refs = refs;
        this.refContributors = refContributors.ToList();
        this.stashes = stashes;
        this.stashActions = stashActions;
        this.worktrees = worktrees;
        this.worktreeActions = worktreeActions;
        this.remotes = remotes;
        this.remoteActions = remoteActions;
        this.status = status;
        this.fileMenus = fileMenus;
        this.operations = operations;
        this.stateSources = stateSources.ToList();
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(RefActionsId, "Branch, remote branch or tag actions…", SymbolRegular.BranchFork24, RefActionsAsync, HasRepo),
            Command(StashActionsId, "Stash actions…", SymbolRegular.Archive24, StashActionsAsync, HasRepo),
            Command(WorktreeActionsId, "Worktree actions…", SymbolRegular.FolderOpen24, WorktreeActionsAsync, HasRepo),
            Command(RemoteActionsId, "Remote actions…", SymbolRegular.CloudArrowUp24, RemoteActionsAsync, HasRepo),
            Command(FileActionsId, "Changed file actions…", SymbolRegular.Document24, FileActionsAsync, HasRepo),
            Command(StashStagedId, "Stash staged changes", SymbolRegular.Archive24, operations.StashStagedAsync, HasRepo),
            Command(StashKeepIndexId, "Stash unstaged changes and keep the staged ones", SymbolRegular.Archive24, operations.StashUnstagedAsync, HasRepo),
            Command(StateActionsId, "Continue, skip or abort the operation in progress…", SymbolRegular.PlayCircle24, StateActionsAsync, HasStateActions),
        ];
    }

    private static PaletteCommand Command(string id, string title, SymbolRegular icon, Func<Task> run, Func<bool> isAvailable)
    {
        return new PaletteCommand(id, title, Category, new AsyncRelayCommand(run), false) { Icon = icon, IsAvailable = isAvailable };
    }

    private bool HasRepo()
    {
        return workspace.Repo is not null;
    }

    private bool HasStateActions()
    {
        return StateActions().Count > 0;
    }

    private IReadOnlyList<MenuItemModel> StateActions()
    {
        return [.. stateSources.SelectMany(source => source.Entries).SelectMany(entry => entry.Actions).Select(action => new MenuItemModel { Header = action.Label, Command = action.Command, IsEnabled = action.Command.CanExecute(null) })];
    }

    private async Task StateActionsAsync()
    {
        await chooser.RunAsync("Operation in progress", StateActions());
    }

    private async Task RefActionsAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        RepoRefs all = await refs.GetRefsAsync(repo, CancellationToken.None);
        List<MenuRefContext> targets =
        [
            .. all.Branches.Select(branch => new MenuRefContext(repo, MenuRefKind.LocalBranch, branch.Name, branch.Id)),
            .. all.RemoteBranches.Select(branch => new MenuRefContext(repo, MenuRefKind.RemoteBranch, branch.Name, branch.Id)),
            .. all.Tags.Select(tag => new MenuRefContext(repo, MenuRefKind.Tag, tag.Name, tag.CommitId)),
        ];

        int? picked = await chooser.PickAsync("Ref actions", [.. targets.Select(Label)]);

        if (picked is { } index)
        {
            MenuRefContext target = targets[index];
            await chooser.RunAsync(Label(target), MenuMerger.Merge(refContributors.SelectMany(contributor => contributor.GetItems(target))));
        }
    }

    private async Task StashActionsAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, CancellationToken.None);
        int? picked = await chooser.PickAsync("Stash actions", [.. entries.Select(entry => $"stash@{{{entry.Index}}} {entry.Message}")]);

        if (picked is { } index)
        {
            await chooser.RunAsync($"stash@{{{entries[index].Index}}}", StashMenuItems.Build(entries[index], stashActions));
        }
    }

    private async Task WorktreeActionsAsync()
    {
        if (workspace.Repo is null)
        {
            return;
        }

        await worktrees.RefreshAsync(true, CancellationToken.None);
        List<RepoWorktreeInfo> listed = [.. worktrees.Worktrees.Where(info => !info.IsBare)];
        string? currentKey = workspace.WorktreeKey;
        int? picked = await chooser.PickAsync("Worktree actions", [.. listed.Select(info => info.DisplayName + (IsCurrent(info, currentKey) ? CurrentSuffix : string.Empty))]);

        if (picked is { } index)
        {
            RepoWorktreeInfo info = listed[index];
            await chooser.RunAsync(info.DisplayName, WorktreeMenuItems.Build(info, IsCurrent(info, currentKey), worktreeActions));
        }
    }

    private async Task RemoteActionsAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        IReadOnlyList<RepoSettingsRemoteInfo> listed = await remotes.ListAsync(repo, CancellationToken.None);
        int? remote = await chooser.PickAsync("Remote actions", [.. listed.Select(info => info.Name)]);

        if (remote is not { } remoteIndex)
        {
            return;
        }

        int? action = await chooser.PickAsync(listed[remoteIndex].Name, RemoteActionLabels);
        IReadOnlyCollection<string> names = [.. listed.Select(info => info.Name)];
        RepoSettingsRemoteInfo target = listed[remoteIndex];

        if (action is { } actionIndex)
        {
            _ = await RunRemoteActionAsync(actionIndex, repo, target, names);
        }
    }

    private Task<bool> RunRemoteActionAsync(int action, RepoContext repo, RepoSettingsRemoteInfo target, IReadOnlyCollection<string> names)
    {
        return action switch
        {
            0 => remoteActions.EditUrlAsync(repo, target),
            1 => remoteActions.RenameAsync(repo, target, names),
            2 => remoteActions.PruneAsync(repo, target),
            _ => remoteActions.RemoveAsync(repo, target),
        };
    }

    private async Task FileActionsAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        StatusWorkingTree current = await status.GetStatusAsync(repo, CancellationToken.None);
        List<ChangesFileItem> items = [.. current.Entries.SelectMany(FilesOf)];
        int? picked = await chooser.PickAsync("Changed file actions", [.. items.Select(Label)]);

        if (picked is { } index)
        {
            ChangesFileItem item = items[index];
            await chooser.RunAsync(item.Path, fileMenus.BuildFileMenu(item, [item]));
        }
    }

    private static IEnumerable<ChangesFileItem> FilesOf(StatusEntry entry)
    {
        if (entry.IsConflicted)
        {
            yield return new ChangesFileItem(ChangesGroupKind.Conflicts, entry, 0, null);
            yield break;
        }

        if (entry.IsStaged)
        {
            yield return new ChangesFileItem(ChangesGroupKind.Staged, entry, 0, null);
        }

        if (entry.IsUnstaged)
        {
            yield return new ChangesFileItem(ChangesGroupKind.Unstaged, entry, 0, null);
        }
    }

    private static string Label(ChangesFileItem item)
    {
        string prefix = item.Group switch
        {
            ChangesGroupKind.Conflicts => ConflictPrefix,
            ChangesGroupKind.Staged => StagedPrefix,
            _ => UnstagedPrefix,
        };

        return prefix + item.Path;
    }

    private static string Label(MenuRefContext target)
    {
        string prefix = target.Kind switch
        {
            MenuRefKind.LocalBranch => LocalPrefix,
            MenuRefKind.RemoteBranch => RemotePrefix,
            _ => TagPrefix,
        };

        return prefix + target.Name;
    }

    private static bool IsCurrent(RepoWorktreeInfo info, string? currentKey)
    {
        return currentKey is not null && WorkspaceKeys.ForWorktree(info.Path) == currentKey;
    }
}
