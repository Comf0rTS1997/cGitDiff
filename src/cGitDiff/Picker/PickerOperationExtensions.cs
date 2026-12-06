using cGitDiff.Core.Repo;
using cGitDiff.Operations;

namespace cGitDiff.Picker;

/// <summary>Shortcuts for running one git call through the operation runner from the picker features.</summary>
public static class PickerOperationExtensions
{
    public static Task<OperationRunResult<bool>> RunWriteAsync(this IOperationRunner runner, string label, bool offerAutostash, Func<CancellationToken, Task> work)
    {
        var request = new OperationRequest<bool>(
            label,
            async (_, cancellationToken) =>
            {
                await work(cancellationToken);
                return true;
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = offerAutostash,
        };

        return runner.RunAsync(request);
    }

    public static Task<OperationRunResult<T>> RunReadAsync<T>(this IOperationRunner runner, string label, Func<CancellationToken, Task<T>> work)
    {
        var request = new OperationRequest<T>(label, (_, cancellationToken) => work(cancellationToken), RepoChangeFlags.None);
        return runner.RunAsync(request);
    }
}
