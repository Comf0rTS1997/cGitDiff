using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Dialogs;

namespace cGitDiff.RepoSettings;

/// <summary>The fields of the Add remote dialog; it confirms only while the name and URL are usable.</summary>
public sealed partial class RepoSettingsRemoteDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private readonly IReadOnlyCollection<string> existingNames;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameError))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UrlError))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string url = string.Empty;

    public RepoSettingsRemoteDialogViewModel(IReadOnlyCollection<string> existingNames)
    {
        this.existingNames = existingNames;
    }

    /// <summary>The problem with the typed name; nothing is shown before the user typed anything.</summary>
    public string? NameError => Name.Length == 0 ? null : RepoSettingsRemoteRules.ValidateName(Name, existingNames);

    public string? UrlError => Url.Length == 0 ? null : RepoSettingsRemoteRules.ValidateUrl(Url);

    public bool CanConfirm => RepoSettingsRemoteRules.ValidateName(Name, existingNames) is null && RepoSettingsRemoteRules.ValidateUrl(Url) is null;
}
