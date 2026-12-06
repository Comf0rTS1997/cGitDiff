using System.Diagnostics;
using System.Text;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using Xunit.Abstractions;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Palette;

/// <summary>The Go to list must stay responsive on a repository with a hundred thousand tracked files.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class PalettePerfTests
{
    private const int FileCount = 100_000;
    private const int FilesPerFolder = 100;
    private static readonly TimeSpan FilterLimit = TimeSpan.FromMilliseconds(150);

    private readonly ITestOutputHelper output;

    public PalettePerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public async Task Filtering_a_hundred_thousand_tracked_files_stays_under_the_limit()
    {
        using var host = new ShellTestHost();
        var git = new FakeGitClient { Stdout = request => request.Args[0] == "ls-files" ? BuildFileList() : string.Empty };
        var launcher = new PaletteLauncher();
        var registry = new PaletteCommandRegistry([]);
        using var palette = new PaletteViewModel(launcher, registry, host.Gate, host.Workspace, new PaletteGoToIndex(host.Workspace, git, new EmptyRefs()), new FakeLogService(), new FakeNavigator(), host.Settings.Store);
        host.Workspace.Focus(ShellSnapshots.Repo);
        launcher.Open(PaletteMode.GoTo);
        var round = 0;

        var result = await PerfMeasure.MeasureAsync("Palette filter over 100,000 files", async () =>
        {
            var folder = ++round % 7;
            var query = $"folder{folder}file9";
            var started = Stopwatch.GetTimestamp();
            palette.Query = query;
            while (palette.Items.Count == 0 || !palette.Items[0].Label.Contains($"/folder{folder}/file9", StringComparison.Ordinal))
            {
                await Task.Delay(1);
            }

            output.WriteLine($"query {query}: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms, {palette.Items.Count} rows");
        });

        PerfMeasure.AssertWithin(result, FilterLimit, output);
    }

    private static string BuildFileList()
    {
        var text = new StringBuilder(FileCount * 40);
        for (var index = 0; index < FileCount; index++)
        {
            text.Append("src/module").Append(index / FilesPerFolder).Append("/folder").Append(index % 7).Append("/file").Append(index).Append(".cs\0");
        }

        return text.ToString();
    }

    private sealed class EmptyRefs : cGitDiff.Core.Repo.IRepoRefService
    {
        public Task<cGitDiff.Core.Repo.RepoRefs> GetRefsAsync(cGitDiff.Core.Repo.RepoContext repo, CancellationToken cancellationToken)
        {
            var head = new cGitDiff.Core.Repo.RepoHeadInfo("main", GitObjectId.Empty);
            return Task.FromResult(new cGitDiff.Core.Repo.RepoRefs([], [], [], head, null));
        }
    }
}
