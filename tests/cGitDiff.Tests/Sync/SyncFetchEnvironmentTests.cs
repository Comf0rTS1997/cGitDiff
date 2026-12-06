using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

public sealed class SyncFetchEnvironmentTests : SyncRemoteFixture
{
    private static readonly string[] AskPassVariables = ["GIT_ASKPASS", "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE"];

    [Fact]
    public async Task A_non_interactive_fetch_starts_git_without_any_askpass_variable()
    {
        GitRequest fetch = await CaptureFetchAsync(new SyncFetchRequest(null, false) { NonInteractive = true });

        var environment = new GitEnvironment { AskPassPath = @"C:\app\cGitDiff.exe" };
        System.Diagnostics.ProcessStartInfo startInfo = GitStartInfoBuilder.Build(environment, fetch);

        Assert.All(AskPassVariables, name => Assert.False(startInfo.Environment.ContainsKey(name), name));
        Assert.Equal("never", startInfo.Environment["GCM_INTERACTIVE"]);
        Assert.Equal("0", startInfo.Environment["GIT_TERMINAL_PROMPT"]);
    }

    [Fact]
    public async Task A_normal_fetch_keeps_the_askpass_variables_so_a_prompt_can_open()
    {
        GitRequest fetch = await CaptureFetchAsync(new SyncFetchRequest(null, false));

        var environment = new GitEnvironment { AskPassPath = @"C:\app\cGitDiff.exe" };
        System.Diagnostics.ProcessStartInfo startInfo = GitStartInfoBuilder.Build(environment, fetch);

        Assert.All(AskPassVariables, name => Assert.True(startInfo.Environment.ContainsKey(name), name));
    }

    [Fact]
    public async Task A_non_interactive_fetch_still_fetches()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false) { NonInteractive = true }, null, CancellationToken.None);

        Assert.Equal(theirs.ToString(), Repo.Git("rev-parse", "origin/main"));
    }

    private async Task<GitRequest> CaptureFetchAsync(SyncFetchRequest request)
    {
        var requests = new List<GitRequest>();
        OpsDecoratedClients clients = OpsDecoratedClients.Recording(Ops.Context.Clients, requests);
        var sync = new SyncService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, Ops.States)));
        RepoContext context = await Ops.OpenAsync(Repo);

        await sync.FetchAsync(context, request, null, CancellationToken.None);

        lock (requests)
        {
            return requests.Single(r => r.Args.Count > 0 && r.Args[0] == "fetch");
        }
    }
}
