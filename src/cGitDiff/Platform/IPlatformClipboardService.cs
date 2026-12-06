namespace cGitDiff.Platform;

/// <summary>Puts text on the Windows clipboard.</summary>
public interface IPlatformClipboardService
{
    void SetText(string text);
}
