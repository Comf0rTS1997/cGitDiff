using System.Windows;
using Microsoft.Win32;

namespace cGitDiff.Platform;

public sealed class PlatformFileDialogService : IPlatformFileDialogService
{
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return Show(dialog) ? dialog.FolderName : null;
    }

    public string? PickFileToOpen(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return Show(dialog) ? dialog.FileName : null;
    }

    public string? PickFileToSave(string title, string suggestedName, string filter)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = suggestedName, OverwritePrompt = true };
        return Show(dialog) ? dialog.FileName : null;
    }

    private static bool Show(CommonDialog dialog)
    {
        var owner = ActiveWindow();
        return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true;
    }

    private static Window? ActiveWindow()
    {
        var windows = Application.Current?.Windows.OfType<Window>().Where(window => window.IsVisible).ToList() ?? [];
        return windows.Find(window => window.IsActive) ?? windows.FirstOrDefault();
    }
}
