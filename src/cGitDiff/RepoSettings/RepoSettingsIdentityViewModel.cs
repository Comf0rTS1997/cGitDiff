using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The Identity section: the name and email this repository commits with, or the global ones.</summary>
public sealed partial class RepoSettingsIdentityViewModel : RepoSettingsSectionViewModel
{
    private const string GlobalNoteText = " Now using your global identity.";
    private const string NoNameText = "Your name";
    private const string NoEmailText = "you@example.com";

    private readonly IRepoSettingsConfigService config;
    private readonly IOperationRunner runner;
    private readonly IToastService toasts;
    private RepoSettingsIdentity loaded = new(null, null, null, null);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(NameError))]
    private string name = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(EmailError))]
    private string email = string.Empty;

    [ObservableProperty]
    private bool hasLocalOverride;

    [ObservableProperty]
    private string globalNote = string.Empty;

    [ObservableProperty]
    private string namePlaceholder = string.Empty;

    [ObservableProperty]
    private string emailPlaceholder = string.Empty;

    public RepoSettingsIdentityViewModel(IRepoSettingsConfigService config, IOperationRunner runner, IToastService toasts, IAppModeGate gate)
        : base("Identity", SymbolRegular.Person24, gate)
    {
        this.config = config;
        this.runner = runner;
        this.toasts = toasts;
    }

    public string? NameError => Name.StartsWith('-') ? "A name cannot start with -." : null;

    public string? EmailError => Email.StartsWith('-') ? "An email cannot start with -." : null;

    protected override void RefreshWriteCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        UseGlobalCommand.NotifyCanExecuteChanged();
    }

    protected override async Task LoadCoreAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        loaded = await config.GetIdentityAsync(repo, cancellationToken);
        Name = loaded.LocalName ?? string.Empty;
        Email = loaded.LocalEmail ?? string.Empty;
        HasLocalOverride = loaded.HasLocalOverride;
        GlobalNote = loaded.HasLocalOverride ? string.Empty : GlobalNoteText;
        NamePlaceholder = loaded.EffectiveName ?? NoNameText;
        EmailPlaceholder = loaded.EffectiveEmail ?? NoEmailText;
        SaveCommand.NotifyCanExecuteChanged();
        UseGlobalCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave()
    {
        var changed = Name.Trim() != (loaded.LocalName ?? string.Empty) || Email.Trim() != (loaded.LocalEmail ?? string.Empty);
        return IsWritable && changed && NameError is null && EmailError is null;
    }

    private bool CanUseGlobal()
    {
        return IsWritable && loaded.HasLocalOverride;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Repo is not { } repo)
        {
            return;
        }

        var result = await runner.RunWriteAsync("Save the identity", false, cancellationToken => config.SetIdentityAsync(repo, Name, Email, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success("Saved the identity of this repository.");
        }

        await ReloadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanUseGlobal))]
    private async Task UseGlobalAsync()
    {
        if (Repo is not { } repo)
        {
            return;
        }

        var result = await runner.RunWriteAsync("Use the global identity", false, cancellationToken => config.UseGlobalIdentityAsync(repo, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success("This repository uses the global identity now.");
        }

        await ReloadAsync();
    }
}
