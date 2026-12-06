using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Menus;
using cGitDiff.Shell;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;

namespace cGitDiff.Bisect;

/// <summary>Adds the ways into a bisect to the commit menu, and while bisecting the verdicts and End bisect.</summary>
public sealed class BisectCommitMenuContributor : IMenuCommitContributor
{
    public const string EntryGroup = "bisect.entry";
    public const string MarkGroup = "bisect.mark";
    public const string EndGroup = "bisect.end";

    // Orders below zero put the bisect items above History's own, as the demo does.
    public const int EntryOrder = -20;
    public const int MarkOrder = -20;
    public const int EndOrder = 100;

    private const string BetweenHeader = "Bisect between these 2 commits…";
    private const string FromFormat = "Bisect from here to {0}…";
    private const string DetachedLabel = "HEAD";
    private const int PairCount = 2;

    private readonly BisectSession session;
    private readonly BisectController controller;
    private readonly IShellRepoMonitor monitor;
    private readonly WindowingPageAccess pages;

    public BisectCommitMenuContributor(BisectSession session, BisectController controller, IShellRepoMonitor monitor, WindowingPageAccess pages)
    {
        this.session = session;
        this.controller = controller;
        this.monitor = monitor;
        this.pages = pages;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuCommitContext context)
    {
        // Every bisect step shows its commit in the main window's History page, which a standalone window must not change.
        if (!pages.CanOpenPages)
        {
            return [];
        }

        return session.State is { } state ? BisectItems(context, state) : EntryItems(context);
    }

    private IReadOnlyList<MenuItemModel> EntryItems(MenuCommitContext context)
    {
        if (context.SelectedCommits.Count == PairCount)
        {
            GitObjectId first = context.SelectedCommits[0];
            GitObjectId second = context.SelectedCommits[1];
            return [Entry(BetweenHeader, () => controller.StartBetweenAsync(first, second))];
        }

        if (context.SelectedCommits.Count == 1 && context.Head is { } head && context.SelectedCommits[0] != head && IsAncestorOfHead(context, context.SelectedCommits[0]))
        {
            GitObjectId good = context.SelectedCommits[0];
            string header = string.Format(CultureInfo.InvariantCulture, FromFormat, monitor.Current.Branch ?? DetachedLabel);
            return [Entry(header, () => controller.StartFromAsync(good, head))];
        }

        return [];
    }

    private static bool IsAncestorOfHead(MenuCommitContext context, GitObjectId commit)
    {
        return context.IsAncestorOfHead?.Invoke(commit) ?? true;
    }

    private IReadOnlyList<MenuItemModel> BisectItems(MenuCommitContext context, BisectState state)
    {
        var items = new List<MenuItemModel>();

        if (state.IsTesting)
        {
            string? reason = DisabledReasonFor(context, state);
            GitObjectId? commit = context.SelectedCommits.Count == 1 ? context.SelectedCommits[0] : null;
            items.Add(Verdict("Mark good", SymbolRegular.Checkmark24, BisectVerdict.Good, MarkOrder, commit, reason));
            items.Add(Verdict("Mark bad", SymbolRegular.Dismiss24, BisectVerdict.Bad, MarkOrder + 1, commit, reason));
            items.Add(Verdict("Skip", SymbolRegular.ArrowForward24, BisectVerdict.Skip, MarkOrder + 2, commit, reason));
        }

        items.Add(new MenuItemModel
        {
            Header = "End bisect",
            Icon = SymbolRegular.Dismiss24,
            Command = controller.EndCommand,
            Group = EndGroup,
            Order = EndOrder,
        });
        return items;
    }

    private static string? DisabledReasonFor(MenuCommitContext context, BisectState state)
    {
        if (context.SelectedCommits.Count != 1)
        {
            return BisectText.SelectOneReason;
        }

        return state.CanMark(context.SelectedCommits[0]) ? null : BisectText.CannotMarkReason;
    }

    private static MenuItemModel Entry(string header, Func<Task> start)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = SymbolRegular.BranchCompare24,
            Command = new AsyncRelayCommand(start),
            Group = EntryGroup,
            Order = EntryOrder,
        };
    }

    private MenuItemModel Verdict(string header, SymbolRegular icon, BisectVerdict verdict, int order, GitObjectId? commit, string? disabledReason)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new AsyncRelayCommand(() => controller.MarkAsync(verdict, commit)),
            IsEnabled = disabledReason is null,
            DisabledReason = disabledReason,
            Group = MarkGroup,
            Order = order,
        };
    }
}
