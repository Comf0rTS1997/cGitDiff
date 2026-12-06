using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Palette;

public sealed class PaletteFuzzyMatcherTests
{
    [Fact]
    public void AnEmptyQuery_MatchesEverything()
    {
        Assert.True(PaletteFuzzyMatcher.TryMatch(string.Empty, "anything", out _));
    }

    [Fact]
    public void TheCharactersMustAppearInOrder_IgnoringCase()
    {
        Assert.True(PaletteFuzzyMatcher.TryMatch("ckout", "Checkout branch", out _));
        Assert.False(PaletteFuzzyMatcher.TryMatch("tuo", "Checkout branch", out _));
    }

    [Fact]
    public void TheMatchedIndices_AreReturnedForHighlighting_AndClearedOnAMiss()
    {
        var marks = new List<int>();

        Assert.True(PaletteFuzzyMatcher.TryMatch("cb", "Checkout branch", marks, out _));
        Assert.Equal([0, 9], marks);

        Assert.False(PaletteFuzzyMatcher.TryMatch("zz", "Checkout branch", marks, out _));
        Assert.Empty(marks);
    }

    [Fact]
    public void ARunOfCharacters_BeatsScatteredOnes()
    {
        PaletteFuzzyMatcher.TryMatch("mer", "merge into current", out var run);
        PaletteFuzzyMatcher.TryMatch("mer", "my very elegant refactoring", out var scattered);

        Assert.True(run > scattered);
    }

    [Fact]
    public void AMatchInTheFileName_BeatsOneInTheFolders()
    {
        PaletteFuzzyMatcher.TryMatch("view", "src/Views/Other.cs", out var folder);
        PaletteFuzzyMatcher.TryMatch("view", "src/Other/View.cs", out var name);

        Assert.True(name > folder);
    }
}

public sealed class PaletteSettingsTests
{
    [Fact]
    public void WithRecent_MovesToTheFront_WithoutDuplicates_WithinTheCap()
    {
        var settings = new PaletteSettings();

        foreach (var id in Enumerable.Range(0, PaletteSettings.MaxRecentCommands + 3).Select(index => $"c{index}"))
        {
            settings = settings.WithRecent(id);
        }

        settings = settings.WithRecent("c5");

        Assert.Equal(PaletteSettings.MaxRecentCommands, settings.RecentCommandIds.Count);
        Assert.Equal("c5", settings.RecentCommandIds[0]);
        Assert.Single(settings.RecentCommandIds, id => id == "c5");
    }
}

public sealed class PaletteViewModelTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly FakeNavigator navigator = new();
    private readonly PaletteLauncher launcher = new();
    private readonly CountingCommand openCommand = new();
    private readonly CountingCommand pullCommand = new();
    private readonly CountingCommand bisectCommand = new();
    private readonly FakeGitClient git = new();
    private readonly FakeLogService log = new();
    private readonly PaletteViewModel palette;

    public PaletteViewModelTests()
    {
        PaletteCommand[] commands =
        [
            new("shell.open", "Open repository", "Repository", openCommand, false) { Gesture = new KeyGesture(Key.O, ModifierKeys.Control) },
            new("shell.pull", "Pull", "Sync", pullCommand, false),
            new("bisect.good", "Bisect: mark good", "Bisect", bisectCommand, true),
            new("shell.hidden", "Hidden command", "Repository", new CountingCommand(), false) { IsAvailable = () => false },
        ];
        var registry = new PaletteCommandRegistry([new FakePaletteSource(commands)]);
        git.Stdout = request => request.Args[0] == "ls-files" ? "README.md\0src/Program.cs\0src/Shell/ShellWindow.cs\0" : string.Empty;
        var index = new PaletteGoToIndex(host.Workspace, git, new FakeRefService());
        palette = new PaletteViewModel(launcher, registry, host.Gate, host.Workspace, index, log, navigator, host.Settings.Store);
        host.Workspace.Focus(ShellSnapshots.Repo);
    }

    public void Dispose()
    {
        palette.Dispose();
        host.Dispose();
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task CtrlShiftP_OpensTheCommandList_WithShortcutsAndWithoutUnavailableOnes()
    {
        launcher.Open(PaletteMode.Commands);

        Assert.True(palette.IsOpen);
        Assert.True(palette.IsCommandMode);
        Assert.Equal(["Bisect: mark good", "Open repository", "Pull"], palette.Items.Select(item => item.Label).Order());
        Assert.Equal("Ctrl+O", palette.Items.Single(item => item.Label == "Open repository").Shortcut);
        await Task.CompletedTask;
    }

    [Fact]
    public void ATypedFilter_NarrowsTheCommands_AndHighlightsTheMatch()
    {
        launcher.Open(PaletteMode.Commands);

        palette.Query = ">pul";

        var item = Assert.Single(palette.Items);
        Assert.Equal("Pull", item.Label);
        Assert.Equal([0, 1, 2], item.Highlights);
    }

    [Fact]
    public void WhileBisecting_OnlyBisectSafeCommandsAreListed()
    {
        host.Gate.SetMode(AppMode.Bisect);

        launcher.Open(PaletteMode.Commands);

        Assert.Equal(["Bisect: mark good"], palette.Items.Select(item => item.Label));
    }

    [Fact]
    public async Task RunningACommand_ClosesThePalette_RunsIt_AndRemembersItAtTheTop()
    {
        launcher.Open(PaletteMode.Commands);

        await palette.ActivateCommand.ExecuteAsync(palette.Items.Single(item => item.Label == "Pull"));

        Assert.False(palette.IsOpen);
        Assert.Equal(1, pullCommand.Executions);
        Assert.Equal(["shell.pull"], host.Settings.Store.Get<PaletteSettings>().RecentCommandIds);

        launcher.Open(PaletteMode.Commands);

        Assert.Equal("Pull", palette.Items[0].Label);
    }

    [Fact]
    public void Enter_RunsTheSelectedRow_AndTheArrowsMoveWithinTheList()
    {
        launcher.Open(PaletteMode.Commands);
        var second = palette.Items[1];

        palette.MoveNextCommand.Execute(null);
        palette.MoveNextCommand.Execute(null);
        palette.MovePreviousCommand.Execute(null);

        Assert.Equal(1, palette.SelectedIndex);
        palette.RunSelectedCommand.Execute(null);
        Assert.False(palette.IsOpen);
        Assert.Equal(1, new[] { openCommand, pullCommand, bisectCommand }.Sum(command => command.Executions));
        Assert.NotNull(second);
    }

    [Fact]
    public async Task CtrlP_FindsFilesByFuzzyPath_AndOpensTheirHistory()
    {
        launcher.Open(PaletteMode.GoTo);
        palette.Query = "shellwin";

        await WaitForAsync(() => palette.Items.Any(item => item.Kind == PaletteItemKind.File));

        var file = palette.Items.First(item => item.Kind == PaletteItemKind.File);
        Assert.Equal("src/Shell/ShellWindow.cs", file.Label);
        await palette.ActivateCommand.ExecuteAsync(file);
        var visit = Assert.Single(navigator.Visits);
        Assert.Equal(WorkspacePageKeys.FileHistory, visit.Key);
        Assert.Equal(new HistoryFilePageRequest("src/Shell/ShellWindow.cs", null), visit.Parameter);
    }

    [Fact]
    public async Task CtrlP_FindsBranchesRemotesAndTags_AndShowsThemInHistory()
    {
        launcher.Open(PaletteMode.GoTo);
        palette.Query = "ma";

        await WaitForAsync(() => palette.Items.Count(item => item.Kind is PaletteItemKind.Branch or PaletteItemKind.Remote) >= 2);

        Assert.Contains(palette.Items, item => item.Kind == PaletteItemKind.Branch && item.Label == "main");
        Assert.Contains(palette.Items, item => item.Kind == PaletteItemKind.Remote && item.Label == "origin/main");
        await palette.ActivateCommand.ExecuteAsync(palette.Items.First(item => item.Kind == PaletteItemKind.Branch));
        Assert.Equal(new HistoryPageRequest(null, "main"), navigator.Visits[0].Parameter);
    }

    [Fact]
    public async Task AnEmptyGoToQuery_ListsTheLocalBranches()
    {
        launcher.Open(PaletteMode.GoTo);

        await WaitForAsync(() => palette.Items.Count > 0);

        Assert.All(palette.Items, item => Assert.Equal(PaletteItemKind.Branch, item.Kind));
    }

    [Fact]
    public async Task ATextQuery_SearchesCommitSubjectsOnTheServer_AfterAShortPause()
    {
        log.SearchResult = [ShellSnapshots.Header("Fix the sync bar")];
        launcher.Open(PaletteMode.GoTo);
        palette.Query = "sync bar";

        await WaitForAsync(() => palette.Items.Any(item => item.Kind == PaletteItemKind.Commit));

        var query = Assert.Single(log.Queries);
        Assert.Equal("sync bar", query.Grep);
        Assert.Equal(HistoryLogScope.AllRefs, query.Scope);
        var commit = palette.Items.First(item => item.Kind == PaletteItemKind.Commit);
        Assert.Equal("0123456 Fix the sync bar", commit.Label);
    }

    [Fact]
    public async Task AShaQuery_ResolvesTheCommitInsteadOfSearching()
    {
        launcher.Open(PaletteMode.GoTo);
        palette.Query = "0123abc";

        await WaitForAsync(() => palette.Items.Any(item => item.Kind == PaletteItemKind.Commit));

        Assert.Empty(log.Queries);
    }

    [Fact]
    public async Task WhileBisecting_GoToLeavesOutFiles()
    {
        host.Gate.SetMode(AppMode.Bisect);
        launcher.Open(PaletteMode.GoTo);
        palette.Query = "program";

        await Task.Delay(100);

        Assert.DoesNotContain(palette.Items, item => item.Kind == PaletteItemKind.File);
    }

    [Fact]
    public void Close_HidesThePalette()
    {
        launcher.Open(PaletteMode.GoTo);

        palette.CloseCommand.Execute(null);

        Assert.False(palette.IsOpen);
    }

    private sealed class FakeRefService : IRepoRefService
    {
        public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            var id = GitObjectId.Parse(ShellSnapshots.FirstId);
            var branches = new[] { new LocalBranchInfo("main", id, true, "origin/main", 0, 0, false, null, DateTimeOffset.UnixEpoch) };
            var remotes = new[] { new RemoteBranchInfo("origin/main", "origin", id, DateTimeOffset.UnixEpoch) };
            var tags = new[] { new TagInfo("v1.0", id, id, false, string.Empty, DateTimeOffset.UnixEpoch) };
            return Task.FromResult(new RepoRefs(branches, remotes, tags, new RepoHeadInfo("main", id), "main"));
        }
    }
}
