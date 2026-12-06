using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Lfs;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Lfs;

/// <summary>Adds Lock, Unlock, Force unlock and Track with Git LFS to every file menu.</summary>
public sealed class LfsFileMenuContributor : IMenuFileContributor
{
    public const string Group = "lfs";
    public const int LockOrder = 100;
    public const int UnlockOrder = 101;
    public const int ForceUnlockOrder = 102;
    public const int TrackOrder = 103;

    private readonly ILfsMarkLookup lookup;
    private readonly LfsActions actions;
    private readonly IAppModeGate gate;

    public LfsFileMenuContributor(ILfsMarkLookup lookup, LfsActions actions, IAppModeGate gate)
    {
        this.lookup = lookup;
        this.actions = actions;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context)
    {
        var plan = LfsMenuPlan.For(context.Repo, context.Paths, lookup);
        var items = new List<MenuItemModel>();

        if (plan.Lockable.Count > 0)
        {
            items.Add(Item("Lock (Git LFS)", SymbolRegular.LockClosed24, LockOrder, () => actions.LockAsync(context.Repo, plan.Lockable)));
        }

        if (plan.LockedByMe.Count > 0)
        {
            items.Add(Item("Unlock (Git LFS)", SymbolRegular.LockOpen24, UnlockOrder, () => actions.UnlockAsync(context.Repo, plan.LockedByMe)));
        }

        if (plan.LockedByOthers.Count > 0)
        {
            items.Add(Item(ForceUnlockHeader(plan.LockedByOthers), SymbolRegular.LockOpen24, ForceUnlockOrder, () => actions.ForceUnlockAsync(context.Repo, plan.LockedByOthers)) with { IsDanger = true });
        }

        if (plan.UntrackedExtensions.Count > 0)
        {
            items.Add(TrackItem(context, plan));
        }

        return items;
    }

    private MenuItemModel Item(string header, SymbolRegular icon, int order, Func<Task> run)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new AsyncRelayCommand(run),
            IsEnabled = gate.IsNormal,
            DisabledReason = gate.DisabledReason,
            Group = Group,
            Order = order,
        };
    }

    private static string ForceUnlockHeader(IReadOnlyList<LfsLockTarget> locks)
    {
        string owners = string.Join(", ", locks.Select(held => held.Owner.Length == 0 ? "someone else" : held.Owner).Distinct(StringComparer.OrdinalIgnoreCase));
        return $"Force unlock (locked by {owners})…";
    }

    private MenuItemModel TrackItem(MenuFileContext context, LfsMenuPlan plan)
    {
        var entries = plan.UntrackedExtensions.Select(extension => TrackEntry(context, extension)).ToList();
        return entries.Count == 1
            ? entries[0] with { Order = TrackOrder }
            : MenuItemModel.Submenu("Track with Git LFS", entries) with { Icon = SymbolRegular.Document24, IsEnabled = gate.IsNormal, DisabledReason = gate.DisabledReason, Group = Group, Order = TrackOrder };
    }

    private MenuItemModel TrackEntry(MenuFileContext context, string extension)
    {
        var pattern = "*" + extension;
        return Item($"Track {pattern} with Git LFS", SymbolRegular.Document24, TrackOrder, () => actions.TrackAsync(context.Repo, pattern));
    }
}
