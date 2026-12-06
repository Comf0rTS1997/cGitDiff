using System.ComponentModel;
using System.IO;
using cGitDiff.Platform;
using cGitDiff.Toasts;

namespace cGitDiff.Changes;

/// <summary>Opens files for the Changes page and tells the user when Windows cannot, instead of letting the exception end the app.</summary>
public sealed class ChangesLauncher
{
    private readonly IPlatformExternalLauncher launcher;
    private readonly IToastService toasts;

    public ChangesLauncher(IPlatformExternalLauncher launcher, IToastService toasts)
    {
        this.launcher = launcher;
        this.toasts = toasts;
    }

    public void OpenFile(string path)
    {
        Guard(() => launcher.OpenFile(path), "open");
    }

    public void ShowInExplorer(string path)
    {
        Guard(() => launcher.ShowInExplorer(path), "show");
    }

    private void Guard(Action launch, string verb)
    {
        try
        {
            launch();
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            toasts.Error($"Could not {verb} the file: {exception.Message}");
        }
    }
}
