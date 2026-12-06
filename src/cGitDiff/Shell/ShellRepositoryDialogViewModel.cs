using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Dialogs;
using cGitDiff.Platform;

namespace cGitDiff.Shell;

/// <summary>Which repository dialog the fields belong to.</summary>
public enum ShellRepositoryDialogKind
{
    Clone,
    Init,
}

/// <summary>The fields of the Clone and Create repository dialogs; the confirm button waits until they are filled in.</summary>
public sealed partial class ShellRepositoryDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private const string PickFolderTitle = "Choose a folder";
    private const string GitSuffix = ".git";
    private static readonly char[] UrlSeparators = ['/', '\\', ':'];

    private readonly IPlatformFileDialogService files;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string url = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string folder = string.Empty;

    public ShellRepositoryDialogViewModel(ShellRepositoryDialogKind kind, IPlatformFileDialogService files)
    {
        Kind = kind;
        this.files = files;
    }

    public ShellRepositoryDialogKind Kind { get; }

    public bool ShowUrl => Kind == ShellRepositoryDialogKind.Clone;

    public string FolderLabel => Kind == ShellRepositoryDialogKind.Clone ? "Into folder" : "Folder";

    public string Hint => Kind == ShellRepositoryDialogKind.Clone
        ? "Runs git clone. Progress shows in the status bar and the folder opens when it is done."
        : "Runs git init with a branch named main in this folder, which is created when it does not exist.";

    public bool CanConfirm => Folder.Trim().Length > 0 && (!ShowUrl || Url.Trim().Length > 0);

    /// <summary>The repository folder name a clone URL implies, such as "project" for git@host:team/project.git.</summary>
    public static string NameFromUrl(string url)
    {
        var trimmed = url.Trim().TrimEnd(UrlSeparators);
        if (trimmed.EndsWith(GitSuffix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^GitSuffix.Length];
        }

        var start = trimmed.LastIndexOfAny(UrlSeparators);
        return start < 0 ? trimmed : trimmed[(start + 1)..];
    }

    [RelayCommand]
    private void Browse()
    {
        var picked = files.PickFolder(PickFolderTitle);
        if (picked is null)
        {
            return;
        }

        var name = ShowUrl ? NameFromUrl(Url) : string.Empty;
        Folder = name.Length > 0 ? System.IO.Path.Combine(picked, name) : picked;
    }
}
