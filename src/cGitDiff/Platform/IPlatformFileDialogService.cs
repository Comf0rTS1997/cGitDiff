namespace cGitDiff.Platform;

/// <summary>Shows the Windows file and folder pickers over the active window; each returns null when the user cancels.</summary>
public interface IPlatformFileDialogService
{
    string? PickFolder(string title);

    /// <summary>The filter uses the Windows form, for example "Patch files|*.patch;*.diff|All files|*.*".</summary>
    string? PickFileToOpen(string title, string filter);

    string? PickFileToSave(string title, string suggestedName, string filter);
}
