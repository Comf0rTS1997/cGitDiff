using cGitDiff.Core.Git;
using cGitDiff.Platform;

namespace cGitDiff.Operations;

/// <summary>Carries git's progress from whatever thread reads stderr to the state on the UI thread.</summary>
public sealed class OperationProgress : IProgress<GitProgress>
{
    private readonly OperationState state;
    private readonly IPlatformUiDispatcher dispatcher;

    public OperationProgress(OperationState state, IPlatformUiDispatcher dispatcher)
    {
        this.state = state;
        this.dispatcher = dispatcher;
    }

    public void Report(GitProgress value)
    {
        dispatcher.Post(() => state.Report(value));
    }
}
