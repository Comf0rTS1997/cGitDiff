using cGitDiff.Blame;
using cGitDiff.History;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>The Blame and File history requests survive a restart as text, and the navigator hands the parsed request to the restored page.</summary>
public sealed class PageRequestTextTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("page-request");
    private readonly SettingsHolder settings;

    public PageRequestTextTests()
    {
        settings = new SettingsHolder(folder);
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    [Theory]
    [InlineData("src/a.cs", "3f2a9c1", 42)]
    [InlineData("src/a.cs", null, null)]
    [InlineData("dir/with|bar and @at.txt", "main", null)]
    [InlineData("dir/a.cs", null, 7)]
    public void A_blame_request_round_trips_through_its_text(string path, string? revision, int? line)
    {
        var request = new BlamePageRequest(path, revision, line);

        Assert.Equal(request, BlamePageRequest.Parse(request.ToPageText()));
    }

    [Theory]
    [InlineData("src/a.cs", "3f2a9c1")]
    [InlineData("src/a.cs", null)]
    [InlineData("dir/with|bar and @at.txt", "v1.0")]
    public void A_file_history_request_round_trips_through_its_text(string path, string? revision)
    {
        var request = new HistoryFilePageRequest(path, revision);

        Assert.Equal(request, HistoryFilePageRequest.Parse(request.ToPageText()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("just a path")]
    [InlineData("rev|1|")]
    public void Text_that_does_not_parse_gives_no_request(string text)
    {
        Assert.Null(BlamePageRequest.Parse(text));
    }

    [Fact]
    public async Task A_restored_page_gets_the_request_it_was_left_on_and_so_does_the_back_stack()
    {
        var blame = new WorkspacePageKey("Blame", WorkspaceSection.History);
        var other = new WorkspacePageKey("Other", WorkspaceSection.History);
        var log = new PageLog();
        var services = new ServiceCollection().AddSingleton(log).BuildServiceProvider();
        WorkspacePageRegistration[] pages =
        [
            new(blame, typeof(FakePage)) { ParseParameter = BlamePageRequest.Parse },
            new(other, typeof(FakePage)),
            new(WorkspacePageKeys.Welcome, typeof(FakePage)),
            new(WorkspacePageKeys.Changes, typeof(FakePage)),
        ];
        var workspace = new FakeWorkspace();
        workspace.Focus(FakeWorkspace.MakeRepo("restart-repo"));
        var request = new BlamePageRequest("src/a.cs", "3f2a9c1", 12);
        var before = new WorkspaceNavigator(services, pages, workspace, new WorkspaceViewState(settings.Store), new FakeToastService());
        await before.NavigateAsync(blame, request);
        await before.NavigateAsync(other, "x");
        before.Dispose();

        var after = new WorkspaceNavigator(services, pages, workspace, new WorkspaceViewState(settings.Store), new FakeToastService());
        await after.RestoreAsync();
        await after.GoBackAsync();
        after.Dispose();

        Assert.Equal(request, log.Created[^1].Parameter);
    }
}
