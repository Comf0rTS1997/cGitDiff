using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Toasts;

namespace cGitDiff.Picker;

/// <summary>Runs a refresh nobody awaits and reports a git or disk failure as a toast instead of losing it.</summary>
public static class PickerBackgroundWork
{
    public static async Task RunAsync(Func<Task> work, IToastService toasts)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
            // A newer refresh replaced this one, so there is nothing to report.
            return;
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            toasts.Error(exception.Message);
        }
    }
}
