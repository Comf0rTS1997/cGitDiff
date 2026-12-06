using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>Builds the diff view model the way the container does, over the given diff service and fakes for everything else.</summary>
internal static class HistoryDiffFactory
{
    public static DiffViewModel Create(
        IDiffService diffs,
        ISettingsStore settings,
        ISafetyGuard safety,
        IOperationRunner runner,
        IPlatformClipboardService clipboard,
        IPlatformExternalLauncher launcher)
    {
        var actions = new DiffFileActions(clipboard, new FakeFileDialogs(), launcher, runner, new DiffExternalTool(GitTestContext.Shared.Clients), settings);
        return new DiffViewModel(diffs, new cGitDiff.Tests.Diff.FakeContentReader(), new cGitDiff.Tests.Changes.FakeLfsMarkProvider(), settings, safety, actions, new DiffActiveView(), []);
    }
}
