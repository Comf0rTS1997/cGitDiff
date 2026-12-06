using System.Runtime.InteropServices;
using System.Windows;
using cGitDiff.Toasts;

namespace cGitDiff.Platform;

/// <summary>Copies text with the clipboard kept after the app exits; one per window, so a busy clipboard is reported in the window that asked.</summary>
public sealed class PlatformClipboardService : IPlatformClipboardService
{
    private const string BusyText = "The text could not be copied because another program is using the clipboard. Try again in a moment.";

    private readonly IToastService toasts;
    private readonly Action<string> write;

    public PlatformClipboardService(IToastService toasts)
        : this(toasts, text => Clipboard.SetDataObject(text, true))
    {
    }

    /// <summary>Lets a test stand in for the Windows clipboard.</summary>
    internal PlatformClipboardService(IToastService toasts, Action<string> write)
    {
        this.toasts = toasts;
        this.write = write;
    }

    public void SetText(string text)
    {
        try
        {
            write(text);
        }
        catch (ExternalException)
        {
            // WPF already retried for about a second; the window tells the user instead of the app ending.
            toasts.Error(BusyText);
        }
    }
}
