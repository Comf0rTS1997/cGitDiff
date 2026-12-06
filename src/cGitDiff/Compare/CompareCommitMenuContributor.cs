using cGitDiff.AppModes;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Git;
using cGitDiff.Menus;
using cGitDiff.Workspace;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Compare;

/// <summary>Adds the compare entries to the commit menu: against HEAD, against the files on disk, against a ref to pick, and the two selected commits.</summary>
public sealed class CompareCommitMenuContributor : IMenuCommitContributor
{
    public const string Group = "commit.compare";

    private const int WithHeadOrder = 100;
    private const int WithDiskOrder = 101;
    private const int PickOrder = 102;
    private const int TwoCommitsOrder = 103;
    private const string HeadRevision = "HEAD";
    private const string AlreadyHeadReason = "This commit is HEAD.";

    private readonly CompareLauncher launcher;
    private readonly IWorkspace workspace;
    private readonly IAppModeGate gate;

    public CompareCommitMenuContributor(CompareLauncher launcher, IWorkspace workspace, IAppModeGate gate)
    {
        this.launcher = launcher;
        this.workspace = workspace;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuCommitContext context)
    {
        // A Compare window needs the window it was asked from, so scopes without a repository offer nothing.
        if (workspace.Repo is null)
        {
            return [];
        }

        IReadOnlyList<MenuItemModel> items = context.SelectedCommits.Count switch
        {
            1 => SingleCommitItems(context.SelectedCommits[0], context.Head),
            2 => [TwoCommitsItem(context.SelectedCommits[0], context.SelectedCommits[1])],
            _ => [],
        };

        return items.DisabledWhileGated(gate);
    }

    private IReadOnlyList<MenuItemModel> SingleCommitItems(GitObjectId id, GitObjectId? head)
    {
        bool isHead = head == id;
        return
        [
            new MenuItemModel
            {
                Header = "Compare with HEAD",
                Icon = SymbolRegular.ArrowSwap24,
                Command = new RelayCommand(() => launcher.Open(new CompareSpec(id.ToString(), HeadRevision, true))),
                IsEnabled = !isHead,
                DisabledReason = AlreadyHeadReason,
                Group = Group,
                Order = WithHeadOrder,
            },
            new MenuItemModel
            {
                Header = "Compare with uncommitted files",
                Icon = SymbolRegular.ArrowSwap24,
                Command = new RelayCommand(() => launcher.Open(new CompareSpec(id.ToString(), null, false))),
                Group = Group,
                Order = WithDiskOrder,
            },
            new MenuItemModel
            {
                Header = "Compare…",
                Icon = SymbolRegular.BranchCompare24,
                Command = new RelayCommand(() => launcher.OpenFrom(id.ToString())),
                Group = Group,
                Order = PickOrder,
            },
        ];
    }

    private MenuItemModel TwoCommitsItem(GitObjectId first, GitObjectId second)
    {
        return new MenuItemModel
        {
            Header = "Compare these 2 commits",
            Icon = SymbolRegular.ArrowSwap24,
            Command = new AsyncRelayCommand(() => launcher.OpenCommitsAsync(first, second)),
            Group = Group,
            Order = TwoCommitsOrder,
        };
    }
}
