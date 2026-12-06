using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Lfs;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Git LFS section: version and hooks, the tracked patterns and the locks.</summary>
public sealed partial class RepoSettingsLfsViewModel : RepoSettingsSectionViewModel
{
    private const string IntroTail = "Files matching these patterns live on the LFS server; git stores a small pointer. Diffs, blame and image compare show the real content.";

    private readonly ILfsService lfs;
    private readonly LfsActions actions;

    [ObservableProperty]
    private bool isAvailable;

    [ObservableProperty]
    private string introText = string.Empty;

    [ObservableProperty]
    private string problem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoPatterns))]
    private IReadOnlyList<LfsPattern> patterns = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoLocks))]
    private IReadOnlyList<RepoSettingsLockRow> locks = [];

    [ObservableProperty]
    private bool isLoadingLocks;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLocksError))]
    private string? locksError;

    public RepoSettingsLfsViewModel(ILfsService lfs, LfsActions actions, IAppModeGate gate)
        : base("Git LFS", SymbolRegular.Document24, gate)
    {
        this.lfs = lfs;
        this.actions = actions;
    }

    public bool HasNoPatterns => Patterns.Count == 0;

    public bool HasNoLocks => Locks.Count == 0;

    public bool HasLocksError => LocksError is not null;

    protected override void RefreshWriteCommands()
    {
        TrackPatternCommand.NotifyCanExecuteChanged();
        UntrackCommand.NotifyCanExecuteChanged();
        ReleaseCommand.NotifyCanExecuteChanged();
    }

    protected override async Task LoadCoreAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var status = await lfs.GetStatusAsync(repo, cancellationToken);
        IsAvailable = status.IsAvailable;
        Problem = status.Problem ?? string.Empty;
        IntroText = IntroTextOf(status);

        if (!status.IsAvailable)
        {
            Patterns = [];
            Locks = [];
            return;
        }

        Patterns = await lfs.GetPatternsAsync(repo, cancellationToken);
        await LoadLocksAsync(repo, cancellationToken);
    }

    private static string IntroTextOf(LfsStatus status)
    {
        if (!status.IsAvailable)
        {
            return string.Empty;
        }

        var filter = status.IsFilterInstalled ? string.Empty : $" · the clean and smudge filter is not set up";
        var hooks = status.AreHooksInstalled ? "hooks installed" : $"missing hooks: {string.Join(", ", status.MissingHooks)}";
        return $"Git LFS {status.Version} · {hooks}{filter}. {IntroTail}";
    }

    private async Task LoadLocksAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        IsLoadingLocks = true;

        try
        {
            var snapshot = await lfs.GetLocksAsync(repo, cancellationToken);
            LocksError = snapshot.Error;
            Locks = [.. snapshot.Locks.OrderBy(held => held.Path, StringComparer.Ordinal).Select(held => new RepoSettingsLockRow(held, ReleaseCommand))];
        }
        finally
        {
            IsLoadingLocks = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task TrackPatternAsync()
    {
        if (Repo is { } repo && await actions.TrackPromptedAsync(repo))
        {
            await ReloadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task UntrackAsync(LfsPattern pattern)
    {
        if (Repo is { } repo)
        {
            await actions.UntrackAsync(repo, pattern);
            await ReloadAsync();
        }
    }

    [RelayCommand]
    private async Task RefreshLocksAsync()
    {
        if (Repo is { } repo)
        {
            await LoadLocksAsync(repo, CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(IsWritable))]
    private async Task ReleaseAsync(RepoSettingsLockRow row)
    {
        if (Repo is not { } repo)
        {
            return;
        }

        if (row.IsMine)
        {
            await actions.UnlockAsync(repo, [row.Path]);
        }
        else
        {
            await actions.ForceUnlockAsync(repo, [new LfsLockTarget(row.Path, row.Owner)]);
        }

        await LoadLocksAsync(repo, CancellationToken.None);
    }
}
