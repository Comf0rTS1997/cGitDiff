namespace cGitDiff.Operations;

/// <summary>How an operation ended; the runner has already told the user about a failure or a cancel.</summary>
public enum OperationStatus
{
    Succeeded,
    Failed,
    Cancelled,
}

public sealed record OperationRunResult<T>(OperationStatus Status, T? Value, Exception? Error)
{
    public bool IsSuccess => Status == OperationStatus.Succeeded;

    public static OperationRunResult<T> Success(T value)
    {
        return new OperationRunResult<T>(OperationStatus.Succeeded, value, null);
    }

    public static OperationRunResult<T> Failure(Exception error)
    {
        return new OperationRunResult<T>(OperationStatus.Failed, default, error);
    }

    public static OperationRunResult<T> Cancelled()
    {
        return new OperationRunResult<T>(OperationStatus.Cancelled, default, null);
    }
}
