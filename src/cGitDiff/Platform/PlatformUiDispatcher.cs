using System.Windows.Threading;

namespace cGitDiff.Platform;

/// <summary>The WPF dispatcher of the thread that created this instance, which is the UI thread in the app.</summary>
public sealed class PlatformUiDispatcher : IPlatformUiDispatcher
{
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

    public bool CheckAccess()
    {
        return dispatcher.CheckAccess();
    }

    public void Post(Action action)
    {
        if (dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    public Task InvokeAsync(Action action)
    {
        return dispatcher.InvokeAsync(action).Task;
    }

    public Task YieldAsync()
    {
        return dispatcher.InvokeAsync(
            static () =>
            {
            },
            DispatcherPriority.Background).Task;
    }
}
