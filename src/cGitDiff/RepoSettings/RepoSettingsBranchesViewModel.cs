using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Branches and upstream section: the repository's default branch and one row per local branch with an upstream drop-down.</summary>
public sealed partial class RepoSettingsBranchesViewModel : RepoSettingsSectionViewModel
{
    private readonly IRepoRefService refs;
    private readonly IBranchService branches;
    private readonly IOperationRunner runner;
    private readonly IToastService toasts;
    private readonly IRepoDefaultBranchService defaults;

    private bool loadingDefaultBranch;

    [ObservableProperty]
    private IReadOnlyList<RepoSettingsBranchRow> rows = [];

    [ObservableProperty]
    private IReadOnlyList<RepoSettingsDefaultBranchOption> defaultBranchOptions = [];

    [ObservableProperty]
    private RepoSettingsDefaultBranchOption? selectedDefaultBranch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDefaultBranchWarning))]
    private string? defaultBranchWarning;

    public RepoSettingsBranchesViewModel(IRepoRefService refs, IBranchService branches, IOperationRunner runner, IToastService toasts, IRepoDefaultBranchService defaults, IAppModeGate gate)
        : base("Branches & upstream", SymbolRegular.BranchFork24, gate)
    {
        this.refs = refs;
        this.branches = branches;
        this.runner = runner;
        this.toasts = toasts;
        this.defaults = defaults;
    }

    public bool HasDefaultBranchWarning => DefaultBranchWarning is not null;

    protected override void RefreshWriteCommands()
    {
        ApplyUpstreamCommand.NotifyCanExecuteChanged();
        SetDefaultBranchCommand.NotifyCanExecuteChanged();
    }

    protected override async Task LoadCoreAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var snapshot = await refs.GetRefsAsync(repo, cancellationToken);
        ShowDefaultBranch(RepoSettingsDefaultBranchOptions.Create(snapshot));
        IReadOnlyList<string> choices = [RepoSettingsBranchRow.NoUpstreamChoice, .. snapshot.RemoteBranches.Select(remote => remote.Name).Order(StringComparer.Ordinal)];
        var apply = ApplyUpstreamCommand;
        Rows =
        [
            .. snapshot.Branches
                .OrderBy(branch => branch.Name, StringComparer.Ordinal)
                .Select(branch => new RepoSettingsBranchRow(branch.Name, branch.IsCurrent, branch.Upstream, branch.UpstreamGone, branch.Ahead, branch.Behind, choices, apply)),
        ];
    }

    partial void OnSelectedDefaultBranchChanged(RepoSettingsDefaultBranchOption? value)
    {
        if (!loadingDefaultBranch && value is not null && SetDefaultBranchCommand.CanExecute(value))
        {
            SetDefaultBranchCommand.Execute(value);
        }
    }

    private void ShowDefaultBranch(RepoSettingsDefaultBranchOptions options)
    {
        loadingDefaultBranch = true;

        try
        {
            DefaultBranchOptions = options.Items;
            SelectedDefaultBranch = options.Selected;
            DefaultBranchWarning = options.Warning;
        }
        finally
        {
            loadingDefaultBranch = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true, CanExecute = nameof(IsWritable))]
    private async Task SetDefaultBranchAsync(RepoSettingsDefaultBranchOption option)
    {
        if (Repo is not { } repo)
        {
            return;
        }

        var branch = option.Value;
        var result = await runner.RunWriteAsync(
            branch is null ? "Set the default branch to Auto" : $"Set the default branch to {branch}",
            false,
            cancellationToken => branch is null
                ? defaults.ResetToAutoAsync(repo, cancellationToken)
                : defaults.SetAsync(repo, branch, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success(branch is null ? "The default branch is picked automatically now." : $"{branch} is the default branch now.");
        }

        await ReloadAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true, CanExecute = nameof(IsWritable))]
    private async Task ApplyUpstreamAsync(RepoSettingsBranchRow row)
    {
        if (Repo is not { } repo)
        {
            return;
        }

        var upstream = row.UpstreamValue;
        var result = await runner.RunWriteAsync(
            upstream is null ? $"Remove the upstream of {row.Name}" : $"Track {upstream} from {row.Name}",
            false,
            cancellationToken => upstream is null
                ? branches.UnsetUpstreamAsync(repo, row.Name, cancellationToken)
                : branches.SetUpstreamAsync(repo, row.Name, upstream, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success(upstream is null ? $"{row.Name} has no upstream now." : $"{row.Name} now tracks {upstream}.");
        }

        await ReloadAsync();
    }
}
