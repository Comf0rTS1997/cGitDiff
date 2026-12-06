using cGitDiff.Changes;
using cGitDiff.Core.Lfs;

namespace cGitDiff.Tests.Changes;

/// <summary>A page that is disposed while its status or its LFS marks are still being read must stop quietly.</summary>
public sealed class ChangesViewModelDisposeTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly ChangesTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task A_status_read_that_finishes_after_the_page_was_disposed_neither_throws_nor_starts_the_marks()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        var held = new TaskCompletionSource();
        host.Status.Gate = held;
        ChangesViewModel vm = host.CreateViewModel();
        Task activation = vm.ActivateAsync(null, CancellationToken.None);
        await host.Status.Called.Task.WaitAsync(Patience);

        vm.Dispose();
        held.SetResult();
        await activation.WaitAsync(Patience);

        Assert.Equal(0, host.Lfs.Calls);
        Assert.Empty(vm.Items);
        Assert.Equal(1, host.Status.Calls);
    }

    [Fact]
    public async Task An_lfs_pass_that_finishes_after_the_page_was_disposed_changes_no_row()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("big.bin"));
        host.Lfs.Marks["big.bin"] = new LfsMark(true, null, false);
        var held = new TaskCompletionSource();
        host.Lfs.Gate = held;
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        ChangesFileItem row = vm.Items.OfType<ChangesFileItem>().Single();

        vm.Dispose();
        held.SetResult();
        await vm.PendingMarks.WaitAsync(Patience);

        Assert.False(row.IsLfs);
        Assert.False(vm.HasStatusError);
    }

    [Fact]
    public async Task A_repository_event_after_dispose_starts_nothing()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int statuses = host.Status.Calls;
        int marks = host.Lfs.Calls;

        vm.Dispose();
        host.Workspace.RequestRefresh(cGitDiff.Core.Repo.RepoChangeFlags.WorkingTree);
        await Task.Delay(100);

        Assert.Equal(statuses, host.Status.Calls);
        Assert.Equal(marks, host.Lfs.Calls);
    }

    [Fact]
    public async Task A_page_that_is_activated_after_it_was_released_stays_asleep()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        vm.Dispose();

        await vm.ActivateAsync(null, CancellationToken.None);
        host.Workspace.RequestRefresh(cGitDiff.Core.Repo.RepoChangeFlags.All);
        await Task.Delay(100);

        Assert.Equal(0, host.Status.Calls);
        Assert.Equal(0, host.Lfs.Calls);
        Assert.Empty(vm.Items);
        Assert.Null(host.Hub.Active);
    }

    [Fact]
    public async Task Disposing_twice_is_harmless()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        Exception? failure = Record.Exception(() =>
        {
            vm.Dispose();
            vm.Dispose();
        });

        Assert.Null(failure);
    }
}
