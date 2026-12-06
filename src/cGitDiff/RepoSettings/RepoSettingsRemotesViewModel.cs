using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Remotes section: name, URL and branch count per remote, with edit, rename, prune and remove.</summary>
public sealed partial class RepoSettingsRemotesViewModel : RepoSettingsSectionViewModel
{
    private readonly IRepoSettingsRemoteService remotes;
    private readonly RepoSettingsRemoteActions actions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private IReadOnlyList<RepoSettingsRemoteRow> rows = [];

    public RepoSettingsRemotesViewModel(IRepoSettingsRemoteService remotes, RepoSettingsRemoteActions actions, IAppModeGate gate)
        : base("Remotes", SymbolRegular.Cloud24, gate)
    {
        this.remotes = remotes;
        this.actions = actions;
    }

    public bool IsEmpty => Rows.Count == 0;

    protected override void RefreshWriteCommands()
    {
        AddCommand.NotifyCanExecuteChanged();
        EditUrlCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        PruneCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    protected override async Task LoadCoreAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var listed = await remotes.ListAsync(repo, cancellationToken);
        Rows = [.. listed.Select(remote => new RepoSettingsRemoteRow(remote))];
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task AddAsync()
    {
        if (Repo is { } repo && await actions.AddAsync(repo, Names()))
        {
            await ReloadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task EditUrlAsync(RepoSettingsRemoteRow row)
    {
        if (Repo is { } repo && await actions.EditUrlAsync(repo, row.Remote))
        {
            await ReloadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task RenameAsync(RepoSettingsRemoteRow row)
    {
        if (Repo is { } repo && await actions.RenameAsync(repo, row.Remote, Names()))
        {
            await ReloadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task PruneAsync(RepoSettingsRemoteRow row)
    {
        if (Repo is { } repo && await actions.PruneAsync(repo, row.Remote))
        {
            await ReloadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task RemoveAsync(RepoSettingsRemoteRow row)
    {
        if (Repo is { } repo && await actions.RemoveAsync(repo, row.Remote))
        {
            await ReloadAsync();
        }
    }

    private List<string> Names()
    {
        return [.. Rows.Select(row => row.Name)];
    }
}
