using cGitDiff.Workspace;

namespace cGitDiff.Tests.App;

public sealed class WorkspaceViewStateTests : IDisposable
{
    private const string KeyA = "c:\\repos\\a";
    private const string KeyB = "c:\\repos\\b";

    private readonly string folder = TempDirectory.Create("viewstate");

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    [Fact]
    public void AMissingBag_IsADefaultRecord()
    {
        using var holder = new SettingsHolder(folder);
        var state = new WorkspaceViewState(holder.Store);

        Assert.Equal(0, state.Get<SampleState>(KeyA).Width);
    }

    [Fact]
    public void EachWorktreeAndEachRecordType_KeepsItsOwnState()
    {
        using var holder = new SettingsHolder(folder);
        var state = new WorkspaceViewState(holder.Store);

        state.Update<SampleState>(KeyA, current => current with { Width = 300 });
        state.Update<SampleState>(KeyB, current => current with { Width = 500 });
        state.Update<OtherState>(KeyA, current => current with { Name = "x" });

        Assert.Equal(300, state.Get<SampleState>(KeyA).Width);
        Assert.Equal(500, state.Get<SampleState>(KeyB).Width);
        Assert.Equal("x", state.Get<OtherState>(KeyA).Name);
        Assert.Equal(string.Empty, state.Get<OtherState>(KeyB).Name);
    }

    [Fact]
    public void State_IsSavedWithTheSettings_AndSurvivesANewStore()
    {
        using (var holder = new SettingsHolder(folder))
        {
            new WorkspaceViewState(holder.Store).Update<SampleState>(KeyA, current => current with { Width = 321, Names = ["a", "b"] });
            holder.Store.Flush();
        }

        using var reopened = new SettingsHolder(folder);
        var restored = new WorkspaceViewState(reopened.Store).Get<SampleState>(KeyA);

        Assert.Equal(321, restored.Width);
        Assert.Equal(["a", "b"], restored.Names);
    }

    [Fact]
    public void AnUnchangedUpdate_DoesNotTouchTheSettings()
    {
        using var holder = new SettingsHolder(folder);
        var state = new WorkspaceViewState(holder.Store);
        state.Update<SampleState>(KeyA, current => current with { Width = 1 });
        var changes = 0;
        holder.Store.Changed += (_, _) => changes++;

        state.Update<SampleState>(KeyA, current => current);

        Assert.Equal(0, changes);
    }

    [Fact]
    public void WorktreeKeys_IgnoreCaseAndTrailingSeparators()
    {
        Assert.Equal(WorkspaceKeys.ForWorktree(@"C:\Repos\App"), WorkspaceKeys.ForWorktree(@"c:\repos\app\"));
    }

    public sealed record SampleState
    {
        public double Width { get; init; }

        public IReadOnlyList<string> Names { get; init; } = [];
    }

    public sealed record OtherState
    {
        public string Name { get; init; } = string.Empty;
    }
}