using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Menus;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.History;

/// <summary>Builds the commit menu: this feature's own items first, then everything other features contribute.</summary>
public sealed class HistoryCommitMenu
{
    public const string CommitGroup = "commit.create";
    public const string ApplyGroup = "apply";
    public const string ResetGroup = "reset";
    public const string CopyGroup = "copy";

    private const int FirstOrder = 0;
    private const string RevertMergeReason = "A merge commit cannot be reverted here.";
    private const string RebaseDetachedReason = "Check out a branch first.";
    private const string AlreadyThereReason = "HEAD is already at this commit.";

    private readonly HistoryCommitActions actions;
    private readonly IAppModeGate gate;
    private readonly IReadOnlyList<IMenuCommitContributor> contributors;

    public HistoryCommitMenu(HistoryCommitActions actions, IAppModeGate gate, IEnumerable<IMenuCommitContributor> contributors)
    {
        this.actions = actions;
        this.gate = gate;
        this.contributors = contributors.ToList();
    }

    public IReadOnlyList<MenuItemModel> Build(HistoryCommitTarget target, IReadOnlyList<GitObjectId> selected, string message)
    {
        return Build(target, selected, message, null);
    }

    public IReadOnlyList<MenuItemModel> Build(HistoryCommitTarget target, IReadOnlyList<GitObjectId> selected, string message, Func<GitObjectId, bool>? isAncestorOfHead)
    {
        var items = new List<MenuItemModel>();

        items.AddRange(ChangingItems(target).DisabledWhileGated(gate));
        items.AddRange(CopyItems(target, message));
        var context = new MenuCommitContext(target.Repo, selected, target.Refs.HeadId.IsEmpty ? null : target.Refs.HeadId) { IsAncestorOfHead = isAncestorOfHead };
        items.AddRange(contributors.SelectMany(contributor => contributor.GetItems(context)));
        return MenuMerger.Merge(items);
    }

    private IEnumerable<MenuItemModel> ChangingItems(HistoryCommitTarget target)
    {
        yield return Item("Checkout", SymbolRegular.CircleLine24, CommitGroup, FirstOrder, () => actions.CheckoutAsync(target));
        yield return Item("Create tag here…", SymbolRegular.Tag24, CommitGroup, FirstOrder + 1, () => actions.CreateTagAsync(target));
        yield return Item($"Cherry-pick onto {target.BranchLabel}", SymbolRegular.ArrowFlowUpRight24, ApplyGroup, FirstOrder + 2, () => actions.CherryPickAsync(target))
            with { IsEnabled = !target.IsHead, DisabledReason = AlreadyThereReason };
        yield return Item("Revert commit", SymbolRegular.ArrowUndo24, ApplyGroup, FirstOrder + 3, () => actions.RevertAsync(target))
            with { IsEnabled = !target.IsMerge, DisabledReason = RevertMergeReason };
        yield return ResetMenu(target);
        yield return Item($"Rebase {target.BranchLabel} onto here", SymbolRegular.ArrowSplit24, ResetGroup, FirstOrder + 5, () => actions.RebaseOntoAsync(target))
            with { IsEnabled = target.CurrentBranch is not null && !target.IsHead, DisabledReason = target.CurrentBranch is null ? RebaseDetachedReason : AlreadyThereReason };
    }

    private MenuItemModel ResetMenu(HistoryCommitTarget target)
    {
        MenuItemModel[] modes =
        [
            Item("Soft — keep changes staged", SymbolRegular.ArrowReset24, string.Empty, FirstOrder, () => actions.ResetAsync(target, MergeResetMode.Soft)),
            Item("Mixed — keep changes unstaged", SymbolRegular.ArrowReset24, string.Empty, FirstOrder + 1, () => actions.ResetAsync(target, MergeResetMode.Mixed)),
            Item("Hard — discard changes…", SymbolRegular.Warning24, string.Empty, FirstOrder + 2, () => actions.ResetAsync(target, MergeResetMode.Hard)) with { IsDanger = true },
        ];

        return new MenuItemModel { Header = $"Reset {target.BranchLabel} to here", Icon = SymbolRegular.ArrowReset24, Children = modes, Group = ResetGroup, Order = FirstOrder + 4 };
    }

    private IEnumerable<MenuItemModel> CopyItems(HistoryCommitTarget target, string message)
    {
        yield return Item("Copy SHA", SymbolRegular.Copy24, CopyGroup, FirstOrder + 6, () => Run(() => actions.CopySha(target)));
        yield return Item("Copy message", SymbolRegular.Copy24, CopyGroup, FirstOrder + 7, () => Run(() => actions.CopyMessage(target, message)));

        if (target.Remote is not null)
        {
            yield return Item("Open on remote", SymbolRegular.Open24, CopyGroup, FirstOrder + 8, () => Run(() => actions.OpenOnRemote(target)));
        }
    }

    private static MenuItemModel Item(string header, SymbolRegular icon, string group, int order, Func<Task> run)
    {
        return new MenuItemModel { Header = header, Icon = icon, Group = group, Order = order, Command = new AsyncRelayCommand(run) };
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
