namespace cGitDiff.Platform;

/// <summary>Hands work to the UI thread so services never touch WPF objects from a worker thread.</summary>
public interface IPlatformUiDispatcher
{
    bool CheckAccess();

    /// <summary>Runs the action now when already on the UI thread, otherwise queues it.</summary>
    void Post(Action action);

    Task InvokeAsync(Action action);

    /// <summary>Completes after input and rendering queued so far had their turn.</summary>
    Task YieldAsync();
}
