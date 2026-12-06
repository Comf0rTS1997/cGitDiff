using cGitDiff.Changes;
using cGitDiff.Conflict;
using cGitDiff.History;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>A page whose selection the navigator reads when the page is left.</summary>
public sealed class SelectingPage : IWorkspacePageViewModel, IPageSelectionSource
{
    public SelectingPage(SelectingPages pages)
    {
        pages.Created.Add(this);
    }

    public object? Parameter { get; private set; }

    public object? SelectionRequest { get; set; }

    public Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        Parameter = parameter;
        return Task.CompletedTask;
    }

    public void Deactivate()
    {
    }
}

public sealed class SelectingPages
{
    public List<SelectingPage> Created { get; } = [];
}

public sealed class ShellNavigatorSelectionTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("navigator-selection");
    private readonly SelectingPages pages = new();
    private readonly FakeWorkspace workspace = new();
    private readonly SettingsHolder settings;
    private readonly WorkspaceNavigator navigator;
    private readonly IServiceProvider services;
    private readonly WorkspacePageRegistration[] registrations =
    [
        new(WorkspacePageKeys.Welcome, typeof(FakePage)),
        new(WorkspacePageKeys.Changes, typeof(SelectingPage)),
        new(WorkspacePageKeys.History, typeof(SelectingPage)),
    ];

    public ShellNavigatorSelectionTests()
    {
        settings = new SettingsHolder(folder);
        services = new ServiceCollection().AddSingleton(pages).AddSingleton(new PageLog()).BuildServiceProvider();
        navigator = Make();
    }

    public void Dispose()
    {
        navigator.Dispose();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    private WorkspaceNavigator Make()
    {
        return new WorkspaceNavigator(services, registrations, workspace, new WorkspaceViewState(settings.Store), new FakeToastService());
    }

    private WorkspaceNavigationState Saved(string worktreeKey)
    {
        return new WorkspaceViewState(settings.Store).Get<WorkspaceNavigationState>(worktreeKey);
    }

    [Fact]
    public async Task TheSelectionOfAPage_IsKeptWhenYouLeaveIt_AndComesBackWithGoBack()
    {
        workspace.Focus(FakeWorkspace.MakeRepo("a"));
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        pages.Created[^1].SelectionRequest = new ChangesPageRequest("src/b.cs");

        await navigator.NavigateAsync(WorkspacePageKeys.History, null);
        await navigator.GoBackAsync();

        Assert.Equal(new ChangesPageRequest("src/b.cs"), pages.Created[^1].Parameter);
    }

    [Fact]
    public async Task ATabToAPage_ReopensItOnWhatWasSelectedThereLast()
    {
        workspace.Focus(FakeWorkspace.MakeRepo("a"));
        await navigator.NavigateAsync(WorkspacePageKeys.History, null);
        var id = GitObjectId.Parse("0123456789abcdef0123456789abcdef01234567");
        pages.Created[^1].SelectionRequest = new HistoryPageRequest(id, null);
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);

        await navigator.NavigateAsync(WorkspacePageKeys.History, null);

        Assert.Equal(new HistoryPageRequest(id, null), pages.Created[^1].Parameter);
    }

    [Fact]
    public async Task APageWithNothingSelected_OpensWithoutAParameter()
    {
        workspace.Focus(FakeWorkspace.MakeRepo("a"));

        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);

        Assert.Null(pages.Created[^1].Parameter);
    }

    [Fact]
    public async Task SwitchingWorktree_SavesTheSelectionUnderTheOldWorktree_AndRestoresItOnReturn()
    {
        var first = FakeWorkspace.MakeRepo("first");
        var second = FakeWorkspace.MakeRepo("second");
        workspace.Focus(first);
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        pages.Created[^1].SelectionRequest = new ChangesPageRequest("a.txt");

        workspace.Focus(second);

        var keyOfFirst = WorkspaceKeys.ForWorktree(first.WorktreeRoot);
        Assert.Equal("a.txt", Saved(keyOfFirst).CurrentParameter);
        Assert.Equal("a.txt", Saved(keyOfFirst).Selections[WorkspacePageKeys.Changes.Id]);
        Assert.DoesNotContain(WorkspacePageKeys.Changes.Id, Saved(WorkspaceKeys.ForWorktree(second.WorktreeRoot)).Selections.Keys);

        workspace.Focus(first);

        Assert.Equal(new ChangesPageRequest("a.txt"), pages.Created[^1].Parameter);
    }

    [Fact]
    public async Task EachWorktreeKeepsItsOwnSelection()
    {
        var first = FakeWorkspace.MakeRepo("first");
        var second = FakeWorkspace.MakeRepo("second");
        workspace.Focus(first);
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        pages.Created[^1].SelectionRequest = new ChangesPageRequest("one.txt");
        workspace.Focus(second);
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        pages.Created[^1].SelectionRequest = new ChangesPageRequest("two.txt");

        workspace.Focus(first);
        Assert.Equal(new ChangesPageRequest("one.txt"), pages.Created[^1].Parameter);
        workspace.Focus(second);

        Assert.Equal(new ChangesPageRequest("two.txt"), pages.Created[^1].Parameter);
    }

    [Fact]
    public async Task TheSelection_SurvivesARestart()
    {
        var repo = FakeWorkspace.MakeRepo("first");
        workspace.Focus(repo);
        await navigator.NavigateAsync(WorkspacePageKeys.History, null);
        var id = GitObjectId.Parse("0123456789abcdef0123456789abcdef01234567");
        pages.Created[^1].SelectionRequest = new HistoryPageRequest(id, null);
        navigator.Dispose();

        using var restarted = Make();
        await restarted.RestoreAsync();

        Assert.Equal(WorkspacePageKeys.History, restarted.CurrentKey);
        Assert.Equal(new HistoryPageRequest(id, null), pages.Created[^1].Parameter);
    }
}

public sealed class WorkspacePageRequestTextTests
{
    [Theory]
    [InlineData("src/a.cs")]
    [InlineData("my docs/a|b.txt")]
    [InlineData("ünï/ċode.cs")]
    public void AChangesPath_RoundTrips(string path)
    {
        var text = WorkspacePageRequestText.ToText(new ChangesPageRequest(path));

        Assert.Equal(path, text);
        Assert.Equal(new ChangesPageRequest(path), WorkspacePageRequestText.Parse(WorkspacePageKeys.Changes.Id, text!));
    }

    [Fact]
    public void ACommit_AndARef_RoundTrip()
    {
        var id = GitObjectId.Parse("0123456789abcdef0123456789abcdef01234567");

        Assert.Equal(new HistoryPageRequest(id, null), WorkspacePageRequestText.Parse(WorkspacePageKeys.History.Id, WorkspacePageRequestText.ToText(new HistoryPageRequest(id, null))!));
        Assert.Equal(new HistoryPageRequest(null, "feature/x"), WorkspacePageRequestText.Parse(WorkspacePageKeys.History.Id, WorkspacePageRequestText.ToText(new HistoryPageRequest(null, "feature/x"))!));
    }

    [Fact]
    public void AConflictPath_RoundTrips()
    {
        Assert.Equal(new ConflictPageRequest("a.txt"), WorkspacePageRequestText.Parse(WorkspacePageKeys.Conflict.Id, WorkspacePageRequestText.ToText(new ConflictPageRequest("a.txt"))!));
    }

    [Theory]
    [InlineData("History", "c:not-a-sha")]
    [InlineData("History", "x:what")]
    [InlineData("History", "")]
    [InlineData("Changes", "")]
    [InlineData("Welcome", "anything")]
    public void TextThatDoesNotParse_GivesNoRequest(string pageId, string text)
    {
        Assert.Null(WorkspacePageRequestText.Parse(pageId, text));
    }

    [Fact]
    public void RequestsWithNothingSelected_HaveNoText()
    {
        Assert.Null(WorkspacePageRequestText.ToText(new ChangesPageRequest(null)));
        Assert.Null(WorkspacePageRequestText.ToText(new HistoryPageRequest(null, null)));
        Assert.Null(WorkspacePageRequestText.ToText(null));
    }
}
