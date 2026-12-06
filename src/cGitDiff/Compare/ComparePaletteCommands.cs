using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Repo;
using cGitDiff.Palette;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Compare;

/// <summary>The palette command that opens a Compare window on the default branch and the current one, ready to be edited there.</summary>
public sealed class ComparePaletteCommands : IPaletteCommandSource
{
    public const string CompareId = "compare.refs";

    private const string Category = "History";
    private const string CurrentRevision = "HEAD";

    private readonly CompareLauncher launcher;
    private readonly IWorkspace workspace;
    private readonly IRepoRefService refs;

    public ComparePaletteCommands(CompareLauncher launcher, IWorkspace workspace, IRepoRefService refs)
    {
        this.launcher = launcher;
        this.workspace = workspace;
        this.refs = refs;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(CompareId, "Compare branches…", Category, new AsyncRelayCommand(CompareAsync), false)
            {
                Icon = SymbolRegular.ArrowSwap24,
                IsAvailable = () => launcher.CanOpen,
            },
        ];
    }

    private async Task CompareAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        RepoRefs all = await refs.GetRefsAsync(repo, CancellationToken.None);
        string? defaultBranch = all.DefaultBranch is { } full ? ShortName(full) : null;
        string from = defaultBranch is not null && defaultBranch != all.Head.BranchName ? defaultBranch : CurrentRevision;
        launcher.Open(new CompareSpec(from, CurrentRevision, true));
    }

    // The default branch comes as a full ref name, which would make a long title.
    private static string ShortName(string fullName)
    {
        if (fullName.StartsWith(RepoRefNames.LocalBranchPrefix, StringComparison.Ordinal))
        {
            return fullName[RepoRefNames.LocalBranchPrefix.Length..];
        }

        return fullName.StartsWith(RepoRefNames.RemoteBranchPrefix, StringComparison.Ordinal) ? fullName[RepoRefNames.RemoteBranchPrefix.Length..] : fullName;
    }
}
