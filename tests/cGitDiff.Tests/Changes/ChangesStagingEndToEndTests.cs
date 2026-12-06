using System.ComponentModel;
using cGitDiff.Changes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Status;
using cGitDiff.Diff;
using cGitDiff.Tests.Diff;

namespace cGitDiff.Tests.Changes;

/// <summary>Drives the real diff view model on a Changes page: a hunk request goes through the host to the real staging service and changes the real index.</summary>
public sealed class ChangesStagingEndToEndTests : IDisposable
{
    private const string FileName = "a.txt";
    private const int LineCount = 60;
    private const int NearTopLine = 3;
    private const int NearBottomLine = 55;

    // A ceiling only: every wait below ends the moment its event arrives, so a loaded machine just takes longer.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly TempRepo repo = TempRepo.Init();
    private readonly ChangesTestHost host;

    public ChangesStagingEndToEndTests()
    {
        GitTestContext git = GitTestContext.Shared;
        repo.CommitFile(FileName, Lines(false, false), "base");
        host = ChangesTestHost.OverCore(new StatusService(git.Clients), new StagingService(git.Clients), DiffTestKit.CreateService());
        host.Workspace.Focus(TestAsync.Run(git.OpenAsync(repo.Path)));
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Staging_the_first_hunk_puts_only_that_hunk_in_the_index()
    {
        repo.Write(FileName, Lines(true, true));
        DiffViewModel diff = await ShowAsync();

        Assert.Equal(DiffStagingSide.Unstaged, diff.StagingSide);
        Assert.Equal(2, diff.Source!.Hunks.Length);
        Task applied = NextRefreshAsync();
        diff.StageHunkCommand.Execute(0);
        await applied;

        string staged = Staged();
        Assert.Contains("top changed", staged, StringComparison.Ordinal);
        Assert.DoesNotContain("bottom changed", staged, StringComparison.Ordinal);
        Assert.Contains("bottom changed", File.ReadAllText(Path.Combine(repo.Path, FileName)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unstaging_a_hunk_from_the_staged_side_removes_only_that_hunk_from_the_index()
    {
        repo.Write(FileName, Lines(true, true));
        repo.Git("add", FileName);
        DiffViewModel diff = await ShowAsync();

        Assert.Equal(DiffStagingSide.Staged, diff.StagingSide);
        Task applied = NextRefreshAsync();
        diff.UnstageHunkCommand.Execute(0);
        await applied;

        string staged = Staged();
        Assert.DoesNotContain("top changed", staged, StringComparison.Ordinal);
        Assert.Contains("bottom changed", staged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Discarding_a_hunk_removes_it_from_the_file_on_disk_after_the_confirmation()
    {
        repo.Write(FileName, Lines(true, true));
        DiffViewModel diff = await ShowAsync();

        Task applied = NextRefreshAsync();
        await diff.DiscardHunkCommand.ExecuteAsync(0);
        await applied;

        string onDisk = File.ReadAllText(Path.Combine(repo.Path, FileName));
        Assert.DoesNotContain("top changed", onDisk, StringComparison.Ordinal);
        Assert.Contains("bottom changed", onDisk, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Staged());
    }

    private async Task<DiffViewModel> ShowAsync()
    {
        ChangesViewModel page = host.CreateViewModel();
        await page.ActivateAsync(null, CancellationToken.None);
        DiffViewModel diff = page.DiffHost.Diff;
        await WaitForSourceAsync(diff);
        return diff;
    }

    // The operation runner asks the workspace to refresh once a patch has been applied, so that request marks the end of the git call.
    private Task NextRefreshAsync()
    {
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, RepoChangedEventArgs e)
        {
            host.Workspace.RepositoryChanged -= OnChanged;
            refreshed.TrySetResult();
        }

        host.Workspace.RepositoryChanged += OnChanged;
        return refreshed.Task.WaitAsync(Patience);
    }

    private static async Task WaitForSourceAsync(DiffViewModel diff)
    {
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (diff.Source is not null)
            {
                loaded.TrySetResult();
            }
        }

        diff.PropertyChanged += OnChanged;

        try
        {
            if (diff.Source is null)
            {
                await loaded.Task.WaitAsync(Patience);
            }
        }
        finally
        {
            diff.PropertyChanged -= OnChanged;
        }
    }

    private string Staged()
    {
        return repo.Git("diff", "--cached", "-U0");
    }

    private static string Lines(bool changeTop, bool changeBottom)
    {
        IEnumerable<string> lines = Enumerable.Range(1, LineCount).Select(number => number switch
        {
            NearTopLine when changeTop => "top changed",
            NearBottomLine when changeBottom => "bottom changed",
            _ => $"line {number}",
        });

        return string.Join('\n', lines) + "\n";
    }
}
