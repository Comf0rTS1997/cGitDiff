using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;

namespace cGitDiff.RepoSettings;

/// <summary>The repository settings window: a list of sections on the left and the chosen one on the right.</summary>
public sealed partial class RepoSettingsViewModel : ObservableObject, IDisposable
{
    private const string DefaultTitle = "Repository settings";
    private const string TitleFormat = "Repository settings — {0}";

    private readonly IAppModeGate gate;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? sectionLoad;
    private RepoContext? repo;

    [ObservableProperty]
    private string title = DefaultTitle;

    [ObservableProperty]
    private RepoSettingsSectionViewModel? selectedSection;

    public RepoSettingsViewModel(
        RepoSettingsBranchesViewModel branches,
        RepoSettingsRemotesViewModel remotes,
        RepoSettingsIdentityViewModel identity,
        RepoSettingsLfsViewModel lfs,
        IAppModeGate gate)
    {
        this.gate = gate;
        Sections = [branches, remotes, identity, lfs];
        gate.ModeChanged += OnModeChanged;
    }

    public IReadOnlyList<RepoSettingsSectionViewModel> Sections { get; }

    /// <summary>Why the window cannot change anything right now, such as bisect; null while it can.</summary>
    public string? DisabledReason => gate.DisabledReason;

    public bool HasDisabledReason => gate.DisabledReason is not null;

    public void Dispose()
    {
        gate.ModeChanged -= OnModeChanged;
        lifetime.Cancel();
        lifetime.Dispose();
    }

    [RelayCommand]
    private Task StartAsync(RepoContext target)
    {
        repo = target;
        Title = string.Format(TitleFormat, target.DisplayName);

        if (SelectedSection is not null)
        {
            return LoadSelectedAsync();
        }

        SelectedSection = Sections[0];
        return Task.CompletedTask;
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(DisabledReason));
        OnPropertyChanged(nameof(HasDisabledReason));
    }

    partial void OnSelectedSectionChanged(RepoSettingsSectionViewModel? value)
    {
        if (value is not null && repo is not null)
        {
            LoadSelectedCommand.Execute(null);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadSelectedAsync()
    {
        if (repo is not { } target || SelectedSection is not { } section)
        {
            return;
        }

        var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = source.Token;
        var previous = sectionLoad;
        sectionLoad = source;
        previous?.Cancel();
        previous?.Dispose();

        try
        {
            await section.LoadAsync(target, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
    }
}
