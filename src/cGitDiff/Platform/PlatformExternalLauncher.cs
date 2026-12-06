using System.ComponentModel;
using System.Diagnostics;

namespace cGitDiff.Platform;

public sealed class PlatformExternalLauncher : IPlatformExternalLauncher
{
    private const string ExplorerExecutable = "explorer.exe";
    private const string TerminalExecutable = "wt.exe";
    private const string ConsoleExecutable = "cmd.exe";
    private const string TerminalDirectoryArgument = "-d";

    private static readonly string[] AllowedSchemes = [Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeMailto];

    public void ShowInExplorer(string path)
    {
        Process.Start(new ProcessStartInfo(ExplorerExecutable, $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
    }

    public void OpenFolder(string folder)
    {
        Process.Start(new ProcessStartInfo(ExplorerExecutable, $"\"{folder}\"") { UseShellExecute = true })?.Dispose();
    }

    public void OpenTerminal(string folder)
    {
        var terminal = new ProcessStartInfo(TerminalExecutable) { UseShellExecute = false };
        terminal.ArgumentList.Add(TerminalDirectoryArgument);
        terminal.ArgumentList.Add(folder);
        try
        {
            Process.Start(terminal)?.Dispose();
        }
        catch (Win32Exception)
        {
            // Windows Terminal is not installed, so the classic console stands in.
            Process.Start(new ProcessStartInfo(ConsoleExecutable) { WorkingDirectory = folder, UseShellExecute = true })?.Dispose();
        }
    }

    public void OpenFile(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    public bool TryOpenUri(Uri uri)
    {
        if (!AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        return true;
    }
}
