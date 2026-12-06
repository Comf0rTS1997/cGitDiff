using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Diff;
using cGitDiff.Operations;
using cGitDiff.Safety;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Blame;
using cGitDiff.Tests.Changes;
using cGitDiff.Tests.Diff;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

/// <summary>The Show changes dialog addresses its stash by commit id, so it keeps showing that stash after the list shifts.</summary>
public sealed class StashDialogByIdTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly string folder = TempDirectory.Create("stash-dialog");
    private readonly SettingsHolder settings;
    private readonly FakeToastService toasts = new();
    private readonly FakeDialogService dialogs = new();

    public StashDialogByIdTests()
    {
        settings = new SettingsHolder(folder);
        repo.CommitFile("a.txt", "base\n", "base");
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
        repo.Dispose();
    }

    [Fact]
    public async Task The_dialog_still_shows_its_own_stash_after_another_stash_was_pushed_on_top()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry first = await StashAsync(context, "first stash content\n");
        IReadOnlyList<DiffFileChange> files = await ops.Stashes.GetFilesAsync(context, first.Id, CancellationToken.None);
        using var dialog = new StashChangesDialogViewModel(context, first.Id, files, NewDiff(), toasts);
        await BlameWait.UntilAsync(() => dialog.Diff.Source is not null);

        await StashAsync(context, "second stash content\n");
        dialog.SelectedFile = null;
        dialog.SelectedFile = files[0];
        await BlameWait.UntilAsync(() => dialog.Diff.Source is not null);

        string shown = string.Join('\n', dialog.Diff.Source!.Hunks.SelectMany(hunk => hunk.Lines).Select(line => line.DisplayText));
        Assert.Contains("first stash content", shown);
        Assert.DoesNotContain("second stash content", shown);
    }

    [Fact]
    public async Task The_stash_commit_target_reads_the_stash_it_names_whatever_its_position_in_the_list()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry first = await StashAsync(context, "first stash content\n");
        await StashAsync(context, "second stash content\n");
        DiffService service = DiffTestKit.CreateService(ops.Context);

        DiffFile diff = await service.GetFileDiffAsync(context, new DiffTarget.StashCommit(first.Id), "a.txt", DiffOptions.Standard, CancellationToken.None);

        Assert.Contains("first stash content", string.Join('\n', diff.Hunks.SelectMany(hunk => hunk.Lines).Select(line => line.DisplayText)));
    }

    private async Task<StashEntry> StashAsync(RepoContext context, string content)
    {
        repo.Write("a.txt", content);
        await ops.Stashes.PushAsync(context, new StashPushRequest("stash", false, false, false, []), CancellationToken.None);
        return (await ops.Stashes.ListAsync(context, CancellationToken.None))[0];
    }

    private DiffViewModel NewDiff()
    {
        var runner = new OperationRunner(new FakeWorkspace(), dialogs, toasts, new FakeAutostash(), new FakeUiDispatcher());
        var safety = new SafetyGuard(settings.Store, dialogs);
        return HistoryDiffFactory.Create(DiffTestKit.CreateService(ops.Context), settings.Store, safety, runner, new FakeClipboard(), new FakeExternalLauncher());
    }
}
