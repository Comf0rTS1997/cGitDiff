using cGitDiff.Changes;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Status;
using cGitDiff.Tests.Blame;
using cGitDiff.Tests.Diff;
using cGitDiff.Tests.Ops;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Changes;

/// <summary>Every stash made from the Changes page says "Changes stashed." with a Pop button that pops that stash if it is still there.</summary>
public sealed class ChangesStashPopTests : IDisposable
{
    private const string StashedText = "Changes stashed.";
    private const string FileName = "a.txt";

    private readonly ChangesTestHost host = new();

    public static TheoryData<string> StashPaths => new() { "all", "staged", "unstaged", "selected", "file" };

    public void Dispose()
    {
        host.Dispose();
    }

    [Theory]
    [MemberData(nameof(StashPaths))]
    public async Task Every_stash_path_of_the_page_offers_pop_on_a_success_toast(string path)
    {
        await StashAsync(path);

        (ToastKind kind, string text, ToastAction action) = Assert.Single(host.Toasts.ActionToasts);
        Assert.Equal(ToastKind.Success, kind);
        Assert.Equal(StashedText, text);
        Assert.Equal("Pop", action.Label);
        Assert.Single(host.Stash.Entries);
    }

    [Fact]
    public async Task Pop_pops_the_stash_that_was_just_made_even_when_a_newer_one_is_on_top()
    {
        await StashAsync("all");
        ToastAction first = host.Toasts.ActionToasts[0].Action;
        var firstId = host.Stash.Entries[0].Id;
        await StashAsync("unstaged");

        first.Invoke();
        await BlameWait.UntilAsync(() => host.Stash.Popped.Count > 0);

        Assert.Equal([firstId], host.Stash.Popped);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text == "Stash popped.");
    }

    [Fact]
    public async Task Pop_says_why_when_the_stash_is_gone_and_pops_nothing()
    {
        await StashAsync("all");
        host.Stash.Entries.Clear();

        host.Toasts.ActionToasts[0].Action.Invoke();
        await BlameWait.UntilAsync(() => host.Toasts.Toasts.Any(toast => toast.Kind == ToastKind.Info));

        Assert.Empty(host.Stash.Popped);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.Contains("no longer in the stash list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_stash_that_found_nothing_to_stash_offers_no_pop()
    {
        host.Stash.PushResult = false;

        await host.Operations.StashAllAsync();

        Assert.Empty(host.Toasts.ActionToasts);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text == "Nothing to stash.");
    }

    [Fact]
    public async Task Pop_brings_the_stashed_file_back_in_a_real_repository()
    {
        using var repo = TempRepo.Init();
        repo.CommitFile(FileName, "base\n", "base");
        repo.Write(FileName, "changed\n");
        var git = GitTestContext.Shared;
        var ops = OpsTestServices.Create();
        using var real = ChangesTestHost.OverCore(new StatusService(git.Clients), new StagingService(git.Clients), DiffTestKit.CreateService(), ops.Stashes);
        real.Workspace.Focus(await ops.OpenAsync(repo));

        await real.Operations.StashAllAsync();

        Assert.Equal("base\n", File.ReadAllText(Path.Combine(repo.Path, FileName)));
        ToastAction pop = Assert.Single(real.Toasts.ActionToasts).Action;
        pop.Invoke();
        await BlameWait.UntilAsync(() => real.Toasts.Toasts.Any(toast => toast.Text == "Stash popped."));
        Assert.Equal("changed\n", File.ReadAllText(Path.Combine(repo.Path, FileName)));
        Assert.Equal(string.Empty, repo.Git("stash", "list", "--format=%H"));
    }

    private Task StashAsync(string path)
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"));

        return path switch
        {
            "all" => host.Operations.StashAllAsync(),
            "staged" => host.Operations.StashStagedAsync(),
            "unstaged" => host.Operations.StashUnstagedAsync(),
            "selected" => host.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")]),
            _ => host.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt")]),
        };
    }
}
