using System.IO;
using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Settings;

namespace cGitDiff.Diff;

/// <summary>What the diff menu does when the host does not handle a request itself: open the file, copy or save the patch, launch the external tool.</summary>
public sealed class DiffFileActions
{
    private const string PatchDialogTitle = "Save patch";
    private const string PatchFilter = "Patch files|*.patch;*.diff|All files|*.*";
    private const string PatchExtension = ".patch";
    private const string ExternalToolLabel = "Open in external diff tool";

    private static readonly UTF8Encoding Utf8WithoutMark = new(false);

    private readonly IPlatformClipboardService clipboard;
    private readonly IPlatformFileDialogService fileDialogs;
    private readonly IPlatformExternalLauncher launcher;
    private readonly IOperationRunner operations;
    private readonly DiffExternalTool externalTool;
    private readonly ISettingsStore settings;

    public DiffFileActions(
        IPlatformClipboardService clipboard,
        IPlatformFileDialogService fileDialogs,
        IPlatformExternalLauncher launcher,
        IOperationRunner operations,
        DiffExternalTool externalTool,
        ISettingsStore settings)
    {
        this.clipboard = clipboard;
        this.fileDialogs = fileDialogs;
        this.launcher = launcher;
        this.operations = operations;
        this.externalTool = externalTool;
        this.settings = settings;
    }

    public void OpenFile(RepoContext repo, string path)
    {
        launcher.OpenFile(Path.Combine(repo.WorktreeRoot, path));
    }

    public void CopyPatch(string patch)
    {
        clipboard.SetText(patch);
    }

    public void CopyPath(string path)
    {
        clipboard.SetText(path);
    }

    public async Task SavePatchAsync(string path, string patch, CancellationToken cancellationToken)
    {
        string suggested = Path.GetFileName(path) + PatchExtension;
        string? target = fileDialogs.PickFileToSave(PatchDialogTitle, suggested, PatchFilter);

        if (target is not null)
        {
            await File.WriteAllTextAsync(target, patch, Utf8WithoutMark, cancellationToken);
        }
    }

    public async Task OpenInExternalToolAsync(DiffLocation location)
    {
        string? tool = settings.Get<SettingsGit>().ExternalDiffTool;
        var request = new OperationRequest<bool>(
            ExternalToolLabel,
            async (_, cancellationToken) =>
            {
                await externalTool.LaunchAsync(location.Repo, location.Target, location.Path, tool, cancellationToken);
                return true;
            },
            RepoChangeFlags.None);
        await operations.RunAsync(request);
    }
}
