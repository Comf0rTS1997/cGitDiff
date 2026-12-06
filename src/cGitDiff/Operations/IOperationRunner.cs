using System.ComponentModel;

namespace cGitDiff.Operations;

/// <summary>Runs a git operation with progress and Cancel in the status bar, shows its failure and refreshes the window afterwards.</summary>
public interface IOperationRunner : INotifyPropertyChanged
{
    /// <summary>The most recently started operation that is still running, for the status bar; null when idle.</summary>
    OperationState? Current { get; }

    /// <summary>Call on the UI thread; it never throws for a git failure or a cancel, the result says what happened.</summary>
    Task<OperationRunResult<T>> RunAsync<T>(OperationRequest<T> request);
}
