using System.IO;
using cGitDiff.Changes;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Changes;

/// <summary>A repository event must not reload a diff or rebuild a list that the event cannot have changed, and a moved primary must reload its diff.</summary>
public sealed class ChangesRefreshTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(150);

    private readonly ChangesTestHost host = new();
    private readonly List<string> folders = [];

    public void Dispose()
    {
        host.Dispose();

        foreach (string folder in folders)
        {
            TempDirectory.Delete(folder);
        }
    }

    [Fact]
    public async Task A_filter_that_hides_the_primary_file_loads_the_diff_of_the_new_primary()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("alpha.cs"), ChangesEntries.Unstaged("beta.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        Assert.Equal("alpha.cs", vm.DiffHost.Diff.Source!.Path);

        vm.Filter = "bet";
        await WaitUntilAsync(() => vm.DiffHost.Diff.Source?.Path == "beta.cs");

        Assert.Equal("beta.cs", vm.Selection.Primary!.Path);
        Assert.Equal("beta.cs", host.Diffs.Requests.Last().Path);
    }

    [Fact]
    public async Task Collapsing_the_folder_of_the_primary_file_loads_the_diff_of_the_new_primary()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a.cs"), ChangesEntries.Unstaged("top.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.ShowTreeCommand.Execute(null);
        vm.SelectItem(vm.Items.OfType<ChangesFileItem>().Single(file => file.Path == "src/a.cs"), false, false);
        Assert.Equal("src/a.cs", vm.DiffHost.Diff.Source!.Path);

        vm.ToggleFolderCommand.Execute(vm.Items.OfType<ChangesFolderItem>().Single(folder => folder.Path == "src"));
        await WaitUntilAsync(() => vm.DiffHost.Diff.Source?.Path == "top.txt");

        Assert.Equal("top.txt", vm.Selection.Primary!.Path);
    }

    [Fact]
    public async Task A_file_that_vanishes_in_a_refresh_moves_the_diff_to_the_file_that_took_its_place()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(vm.Items.OfType<ChangesFileItem>().Single(file => file.Path == "b.txt"), false, false);

        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        host.Workspace.RequestRefresh(RepoChangeFlags.Index | RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => vm.Selection.Primary?.Path == "a.txt" && vm.DiffHost.Diff.Source?.Path == "a.txt");

        Assert.Equal("a.txt", vm.DiffHost.Diff.Source!.Path);
    }

    [Fact]
    public async Task A_refs_only_event_refreshes_the_status_but_does_not_reload_the_diff()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int diffs = host.Diffs.Requests.Count;
        int statuses = host.Status.Calls;

        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await WaitUntilAsync(() => host.Status.Calls > statuses);
        await Task.Delay(QuietPeriod);

        Assert.Equal(diffs, host.Diffs.Requests.Count);
    }

    [Fact]
    public async Task An_index_event_reloads_the_diff_of_a_staged_file_and_a_working_tree_event_does_not()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int diffs = host.Diffs.Requests.Count;
        int statuses = host.Status.Calls;

        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => host.Status.Calls > statuses);
        await Task.Delay(QuietPeriod);
        Assert.Equal(diffs, host.Diffs.Requests.Count);

        host.Workspace.RequestRefresh(RepoChangeFlags.Index);
        await WaitUntilAsync(() => host.Diffs.Requests.Count > diffs);
    }

    [Fact]
    public async Task A_working_tree_event_reloads_an_unstaged_diff_only_when_that_file_changed_on_disk()
    {
        string name = "changes-stamp-" + Guid.NewGuid().ToString("N");
        string root = Path.Combine(Path.GetTempPath(), name);
        folders.Add(root);
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one");
        host.Workspace.Focus(FakeWorkspace.MakeRepo(name));
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int diffs = host.Diffs.Requests.Count;
        int statuses = host.Status.Calls;

        await File.WriteAllTextAsync(Path.Combine(root, "elsewhere.log"), "noise");
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => host.Status.Calls > statuses);
        await Task.Delay(QuietPeriod);
        Assert.Equal(diffs, host.Diffs.Requests.Count);

        await File.WriteAllTextAsync(file, "one and more");
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => host.Diffs.Requests.Count > diffs);
    }

    [Fact]
    public async Task A_refresh_that_changes_nothing_keeps_the_rows_and_does_not_touch_the_list()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        ChangesListItem[] rows = [.. vm.Items];
        int changes = 0;
        vm.Items.CollectionChanged += (_, _) => changes++;
        int statuses = host.Status.Calls;

        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => host.Status.Calls > statuses);
        await Task.Delay(QuietPeriod);

        Assert.Equal(0, changes);
        Assert.All(rows.Zip(vm.Items), pair => Assert.Same(pair.First, pair.Second));
    }

    [Fact]
    public async Task A_refresh_that_adds_one_file_changes_the_list_in_place()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        ChangesFileItem keptA = vm.Items.OfType<ChangesFileItem>().Single(file => file.Path == "a.txt");
        int resets = 0;
        vm.Items.CollectionChanged += (_, e) => resets += e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset ? 1 : 0;

        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => vm.Items.OfType<ChangesFileItem>().Any(file => file.Path == "b.txt"));

        Assert.Equal(0, resets);
        Assert.Same(keptA, vm.Items.OfType<ChangesFileItem>().Single(file => file.Path == "a.txt"));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + WaitLimit;

        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(10);
        }
    }
}
