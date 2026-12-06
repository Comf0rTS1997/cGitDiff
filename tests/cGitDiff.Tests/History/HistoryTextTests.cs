using System.Globalization;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(10, "just now")]
    [InlineData(300, "5 min ago")]
    [InlineData(7_200, "2 h ago")]
    [InlineData(86_400, "yesterday")]
    [InlineData(3 * 86_400, "3 days ago")]
    [InlineData(13 * 86_400, "13 days ago")]
    [InlineData(15 * 86_400, "2 weeks ago")]
    [InlineData(45 * 86_400, "6 weeks ago")]
    [InlineData(95 * 86_400, "3 months ago")]
    [InlineData(400 * 86_400, "1 year ago")]
    [InlineData(800 * 86_400, "2 years ago")]
    public void Ages_read_as_short_phrases(int seconds, string expected)
    {
        Assert.Equal(expected, HistoryTimeText.Age(Now.AddSeconds(-seconds), Now));
    }

    [Fact]
    public void The_exact_time_reads_as_month_day_year_and_the_time_without_a_weekday()
    {
        var time = new DateTimeOffset(2026, 11, 5, 10, 30, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 11, 5, 10, 30, 0)));
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            string expectedTime = time.ToString("t", CultureInfo.CurrentCulture);
            Assert.Equal($"Nov 5, 2026, {expectedTime}", HistoryTimeText.Exact(time));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Plain_search_text_searches_messages()
    {
        HistorySearch search = HistorySearch.Parse("  fix the parser ", pickaxe: false);

        Assert.Equal("fix the parser", search.Grep);
        Assert.Null(search.CommitIdText);
        Assert.Null(search.Author);
    }

    [Theory]
    [InlineData("a1b2c3d")]
    [InlineData("A1B2C3D4E5")]
    public void Hex_text_may_also_be_a_commit_id(string text)
    {
        HistorySearch search = HistorySearch.Parse(text, pickaxe: false);

        Assert.Equal(text, search.CommitIdText);
        Assert.Equal(text, search.Grep);
    }

    [Fact]
    public void Short_hex_text_is_only_a_message_search()
    {
        Assert.Null(HistorySearch.Parse("abc", pickaxe: false).CommitIdText);
    }

    [Fact]
    public void Prefixes_pick_the_author_or_the_path()
    {
        HistorySearch byAuthor = HistorySearch.Parse("author: Ann", pickaxe: false);
        HistorySearch byPath = HistorySearch.Parse("path:src/History", pickaxe: false);

        Assert.Equal("Ann", byAuthor.Author);
        Assert.Null(byAuthor.Grep);
        Assert.Equal("src/History", byPath.Path);
        Assert.True(HistorySearch.Parse("author:", pickaxe: false).IsEmpty);
    }

    [Fact]
    public void The_pickaxe_toggle_turns_the_text_into_a_pickaxe_search()
    {
        HistorySearch search = HistorySearch.Parse("needle", pickaxe: true);

        Assert.Equal("needle", search.PickaxeText);
        Assert.Null(search.Grep);
    }

    [Fact]
    public void The_author_dropdown_wins_over_an_author_in_the_text()
    {
        HistorySearch search = HistorySearch.Parse("author:Ann", pickaxe: false);

        HistoryLogQuery query = search.Apply(new HistoryLogQuery(), "Bob");

        Assert.Equal("Bob", query.Author);
        Assert.Equal("Ann", search.Apply(new HistoryLogQuery(), null).Author);
    }

    [Theory]
    [InlineData("https://github.com/acme/tool.git", HistoryRemoteHost.GitHub, "https://github.com/acme/tool")]
    [InlineData("git@github.com:acme/tool.git", HistoryRemoteHost.GitHub, "https://github.com/acme/tool")]
    [InlineData("ssh://git@github.com:22/acme/tool.git", HistoryRemoteHost.GitHub, "https://github.com/acme/tool")]
    [InlineData("https://gitlab.com/group/sub/tool.git", HistoryRemoteHost.GitLab, "https://gitlab.com/group/sub/tool")]
    [InlineData("git@gitlab.example.org:group/tool.git", HistoryRemoteHost.GitLab, "https://gitlab.example.org/group/tool")]
    [InlineData("https://dev.azure.com/org/proj/_git/tool", HistoryRemoteHost.AzureDevOps, "https://dev.azure.com/org/proj/_git/tool")]
    [InlineData("https://org@dev.azure.com/org/proj/_git/tool", HistoryRemoteHost.AzureDevOps, "https://dev.azure.com/org/proj/_git/tool")]
    [InlineData("git@ssh.dev.azure.com:v3/org/proj/tool", HistoryRemoteHost.AzureDevOps, "https://dev.azure.com/org/proj/_git/tool")]
    [InlineData("https://org.visualstudio.com/proj/_git/tool", HistoryRemoteHost.AzureDevOps, "https://org.visualstudio.com/proj/_git/tool")]
    public void Known_hosts_give_the_web_address_of_the_repository(string remoteUrl, HistoryRemoteHost host, string webBase)
    {
        HistoryRemoteLink? link = HistoryRemoteLinkParser.TryParse(remoteUrl);

        Assert.NotNull(link);
        Assert.Equal(host, link.Host);
        Assert.Equal(webBase, link.WebBase);
    }

    [Theory]
    [InlineData("https://example.com/acme/tool.git")]
    [InlineData(@"C:\repos\tool")]
    [InlineData("/srv/git/tool.git")]
    [InlineData("")]
    public void Unknown_hosts_and_local_paths_give_no_link(string remoteUrl)
    {
        Assert.Null(HistoryRemoteLinkParser.TryParse(remoteUrl));
    }

    [Fact]
    public void A_non_default_https_port_and_a_plain_http_scheme_are_kept()
    {
        HistoryRemoteLink? port = HistoryRemoteLinkParser.TryParse("https://gitlab.corp:8443/group/tool.git");
        HistoryRemoteLink? plain = HistoryRemoteLinkParser.TryParse("http://github.example/acme/tool.git");
        HistoryRemoteLink? ssh = HistoryRemoteLinkParser.TryParse("ssh://git@gitlab.corp:2222/group/tool.git");

        Assert.Equal("https://gitlab.corp:8443/group/tool", port?.WebBase);
        Assert.Equal("http://github.example/acme/tool", plain?.WebBase);
        Assert.Equal("https://gitlab.corp/group/tool", ssh?.WebBase);
    }

    [Fact]
    public void Commit_pages_follow_the_pattern_of_each_host()
    {
        GitObjectId id = HistoryTestGraph.IdOf("c");

        Assert.Equal($"https://github.com/a/b/commit/{id}", HistoryRemoteLinkParser.TryParse("https://github.com/a/b")!.CommitUri(id).ToString());
        Assert.Equal($"https://gitlab.com/a/b/-/commit/{id}", HistoryRemoteLinkParser.TryParse("https://gitlab.com/a/b")!.CommitUri(id).ToString());
        Assert.Equal($"https://dev.azure.com/o/p/_git/r/commit/{id}", HistoryRemoteLinkParser.TryParse("https://dev.azure.com/o/p/_git/r")!.CommitUri(id).ToString());
    }

    [Fact]
    public async Task The_remote_link_service_reads_the_url_of_the_preferred_remote_else_origin()
    {
        using TempRepo repo = TempRepo.Init();
        repo.Git("remote", "add", "origin", "https://github.com/acme/tool.git");
        repo.Git("remote", "add", "fork", "git@gitlab.com:me/tool.git");
        var service = new HistoryRemoteLinkService(repo.Context.Clients);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryRemoteLink? byDefault = await service.GetLinkAsync(context, null, CancellationToken.None);
        HistoryRemoteLink? preferred = await service.GetLinkAsync(context, "fork", CancellationToken.None);

        Assert.Equal(HistoryRemoteHost.GitHub, byDefault?.Host);
        Assert.Equal(HistoryRemoteHost.GitLab, preferred?.Host);
    }

    [Fact]
    public async Task A_repository_without_remotes_has_no_link()
    {
        using TempRepo repo = TempRepo.Init();
        var service = new HistoryRemoteLinkService(repo.Context.Clients);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        Assert.Null(await service.GetLinkAsync(context, null, CancellationToken.None));
    }
}
