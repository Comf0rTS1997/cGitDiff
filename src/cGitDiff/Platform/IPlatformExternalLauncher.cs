namespace cGitDiff.Platform;

/// <summary>Starts other programs for the user: Explorer, a terminal, the default app of a file and the browser.</summary>
public interface IPlatformExternalLauncher
{
    /// <summary>Opens Explorer with the file or folder selected.</summary>
    void ShowInExplorer(string path);

    void OpenFolder(string folder);

    /// <summary>Opens Windows Terminal in the folder, or a plain console when it is not installed.</summary>
    void OpenTerminal(string folder);

    /// <summary>Opens the file with the program Windows associates with it.</summary>
    void OpenFile(string path);

    /// <summary>Opens http, https and mailto links; any other scheme is refused and false is returned.</summary>
    bool TryOpenUri(Uri uri);
}
