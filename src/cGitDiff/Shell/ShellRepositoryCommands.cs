using System.IO;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>Open, clone and create a repository for the window; the menu, the palette and the welcome page share it.</summary>
public sealed class ShellRepositoryCommands
{
    private const string OpenFolderTitle = "Open repository";
    private const string NotARepositoryText = "not a git repository";
    private const string InitialBranch = "main";
    private const string InitTitle = "Initialize a repository here?";
    private const string InitMessageFormat = "{0} is not a Git repository. Create one in it?";
    private const string InitConfirm = "Initialize";
    private const string CancelText = "Cancel";
    private const string OpenFailedTitle = "Could not open the folder";
    private const string FolderMissingFormat = "{0} is not a folder.";
    private const string DropRefusedFormat = "{0}. Finish or reset the bisect before you open another repository in this window.";

    private readonly IWorkspace workspace;
    private readonly IWindowingService windows;
    private readonly IPlatformFileDialogService files;
    private readonly IDialogService dialogs;
    private readonly IOperationRunner runner;
    private readonly IGitClientFactory clients;
    private readonly RepoLocator locator;
    private readonly IToastService toasts;

    public ShellRepositoryCommands(
        IWorkspace workspace,
        IWindowingService windows,
        IPlatformFileDialogService files,
        IDialogService dialogs,
        IOperationRunner runner,
        IGitClientFactory clients,
        RepoLocator locator,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.windows = windows;
        this.files = files;
        this.dialogs = dialogs;
        this.runner = runner;
        this.clients = clients;
        this.locator = locator;
        this.toasts = toasts;
    }

    /// <summary>Asks for a folder and opens it; does nothing when the user cancels.</summary>
    public async Task PickAndOpenAsync()
    {
        var folder = files.PickFolder(OpenFolderTitle);
        if (folder is not null)
        {
            await OpenPathAsync(folder);
        }
    }

    /// <summary>Opens a dropped path; while bisecting the window keeps its repository and says why.</summary>
    public Task OpenDroppedAsync(string path, IAppModeGate gate)
    {
        if (gate.IsNormal)
        {
            return OpenPathAsync(path);
        }

        toasts.Show(ToastKind.Warning, string.Format(DropRefusedFormat, gate.DisabledReason));
        return Task.CompletedTask;
    }

    /// <summary>Opens the repository of the path in this window; a folder that is no repository offers to become one.</summary>
    public async Task OpenPathAsync(string path)
    {
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            toasts.Error(string.Format(FolderMissingFormat, path));
            return;
        }

        var isRepository = await TryLocateAsync(folder);
        if (isRepository is null)
        {
            return;
        }

        if (isRepository.Value)
        {
            await windows.FocusWorktreeAsync(workspace, folder);
            return;
        }

        var offer = new ConfirmDialogRequest(InitTitle, string.Format(InitMessageFormat, folder), InitConfirm, CancelText);
        if (await dialogs.ConfirmAsync(offer))
        {
            await InitializeAsync(folder);
        }
    }

    public async Task CloneAsync()
    {
        var model = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Clone, files);
        var request = new CustomDialogRequest("Clone repository", model, "Clone", CancelText);
        if (!await dialogs.ShowCustomAsync(request))
        {
            return;
        }

        var url = model.Url.Trim();
        var folder = Path.GetFullPath(model.Folder.Trim());
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) ?? folder;
        var result = await runner.RunAsync(new OperationRequest<bool>(
            $"Clone {ShellRepositoryDialogViewModel.NameFromUrl(url)}",
            async (progress, token) =>
            {
                Directory.CreateDirectory(parent);
                var clone = new GitRequest
                {
                    WorkingDirectory = parent,
                    Args = ["clone", "--progress", "--", url, folder],
                    Access = GitAccess.Write,
                    Progress = progress,
                    CancelKillsWrite = true,
                };
                await clients.Unscoped.RunAsync(clone, token);
                return true;
            },
            RepoChangeFlags.None));
        if (result.IsSuccess)
        {
            await windows.FocusWorktreeAsync(workspace, folder);
        }
    }

    public async Task InitAsync()
    {
        var model = new ShellRepositoryDialogViewModel(ShellRepositoryDialogKind.Init, files);
        var request = new CustomDialogRequest("Create repository", model, "Create", CancelText);
        if (await dialogs.ShowCustomAsync(request))
        {
            await InitializeAsync(Path.GetFullPath(model.Folder.Trim()));
        }
    }

    private async Task InitializeAsync(string folder)
    {
        var result = await runner.RunAsync(new OperationRequest<bool>(
            "Create repository",
            async (_, token) =>
            {
                Directory.CreateDirectory(folder);
                var init = GitRequest.Write(folder, "init", "-b", InitialBranch);
                await clients.Unscoped.RunAsync(init, token);
                return true;
            },
            RepoChangeFlags.None));
        if (result.IsSuccess)
        {
            await windows.FocusWorktreeAsync(workspace, folder);
        }
    }

    /// <summary>True for a repository, false for a plain folder, null when the check failed and the user was told.</summary>
    private async Task<bool?> TryLocateAsync(string folder)
    {
        try
        {
            await locator.OpenAsync(folder, CancellationToken.None);
            return true;
        }
        catch (GitError error) when (error.Stderr.Contains(NotARepositoryText, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        catch (GitError error)
        {
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(OpenFailedTitle, error));
            return null;
        }
    }
}
