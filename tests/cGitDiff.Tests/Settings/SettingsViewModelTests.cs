using System.Windows.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Settings;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private static readonly TimeSpan AnswerSettlePause = TimeSpan.FromMilliseconds(300);

    private readonly GitTestContext context = new();
    private readonly string privateConfigFolder = TempDirectory.Create("settings-git-config");
    private readonly SettingsViewModel viewModel;

    public SettingsViewModelTests()
    {
        // The signing toggle writes the global config, and the shared test config is read by every test running in parallel.
        var privateConfig = Path.Combine(privateConfigFolder, "gitconfig");
        File.Copy(GitTestEnvironment.GlobalConfigPath, privateConfig);
        context.GitEnv.SetVariable("GIT_CONFIG_GLOBAL", privateConfig);
        var applier = new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients);
        TestAsync.Run(applier.ProbeAsync(CancellationToken.None));
        viewModel = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, applier, host.Files, new SettingsGitSigningConfig(context.Clients));
    }

    public void Dispose()
    {
        host.Dispose();
        TempDirectory.Delete(privateConfigFolder);
    }

    private T Saved<T>()
        where T : class, new()
    {
        return host.Settings.Store.Get<T>();
    }

    [Fact]
    public void ItStartsWithTheSavedValues()
    {
        host.Settings.Store.Update<DiffSettings>(current => current with { Mode = DiffViewMode.Inline, ContextLines = 10, TabWidth = 2 });

        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));

        Assert.Equal(DiffViewMode.Inline, fresh.DiffMode);
        Assert.Equal(10, fresh.ContextLines);
        Assert.Equal(2, fresh.TabWidth);
    }

    [Fact]
    public void TheAnimationChoices_AreOn_UseSystemSetting_AndOff_InThatOrder()
    {
        Assert.Equal([MotionPreference.On, MotionPreference.System, MotionPreference.Off], viewModel.AnimationChoices.Select(choice => choice.Value));
        Assert.Equal(["On", "Use system setting", "Off"], viewModel.AnimationChoices.Select(choice => choice.Label));
    }

    [Fact]
    public void AFreshStore_SelectsOn_AndASavedChoiceIsSelectedInstead()
    {
        Assert.Equal(MotionPreference.On, viewModel.SelectedAnimations);

        host.Settings.Store.Update<ShellSettings>(current => current with { Animations = MotionPreference.System });
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));

        Assert.Equal(MotionPreference.System, fresh.SelectedAnimations);
    }

    [Fact]
    public async Task SavingTheDialog_WritesTheChosenAnimationSettingToTheRecord_AndNothingBefore()
    {
        viewModel.SelectedAnimations = MotionPreference.Off;

        Assert.Equal(MotionPreference.On, Saved<ShellSettings>().Animations);

        await viewModel.SaveAsync();

        Assert.Equal(MotionPreference.Off, Saved<ShellSettings>().Animations);
        Assert.Equal(MotionPreference.Off, host.Motion.Preference);
    }

    [Fact]
    public async Task AFreshStore_ShowsTheDefaultCodeFont_AndSavingKeepsItAsNoFont()
    {
        Assert.Equal("Cascadia Mono", viewModel.CodeFont);

        await viewModel.SaveAsync();
        Assert.Null(Saved<DiffSettings>().CodeFontFamily);

        viewModel.CodeFont = "  ";
        await viewModel.SaveAsync();
        Assert.Null(Saved<DiffSettings>().CodeFontFamily);

        viewModel.CodeFont = "Consolas";
        await viewModel.SaveAsync();
        Assert.Equal("Consolas", Saved<DiffSettings>().CodeFontFamily);
    }

    [Fact]
    public async Task NothingIsWritten_UntilTheDialogIsSaved()
    {
        viewModel.DiffMode = DiffViewMode.Inline;
        viewModel.AutoFetchMinutes = 30;
        viewModel.ConfirmDiscard = false;
        viewModel.WriteCommitGraph = false;
        viewModel.SelectedTheme = ThemePreference.Dark;

        Assert.NotEqual(DiffViewMode.Inline, Saved<DiffSettings>().Mode);
        Assert.NotEqual(30, Saved<SettingsGit>().AutoFetchMinutes);
        Assert.True(Saved<SafetySettings>().ConfirmDiscard);
        Assert.True(Saved<HistorySettings>().WriteCommitGraph);
        Assert.NotEqual(ThemePreference.Dark, host.Theme.Preference);

        await viewModel.SaveAsync();

        Assert.Equal(DiffViewMode.Inline, Saved<DiffSettings>().Mode);
        Assert.Equal(ThemePreference.Dark, host.Theme.Preference);
    }

    [Fact]
    public async Task CollapsingUnchangedRegions_IsOffUntilTheUserTurnsItOn_AndIsSavedAndLoadedWithTheDiffValues()
    {
        Assert.False(viewModel.CollapseUnchanged);
        Assert.False(Saved<DiffSettings>().CollapseUnchanged);

        viewModel.CollapseUnchanged = true;
        await viewModel.SaveAsync();

        Assert.True(Saved<DiffSettings>().CollapseUnchanged);
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));
        Assert.True(fresh.CollapseUnchanged);
    }

    [Fact]
    public async Task EveryDiffValue_IsSavedWhenTheDialogIsSaved()
    {
        viewModel.DiffMode = DiffViewMode.Inline;
        viewModel.ContextLines = DiffOptions.FullFileContext;
        viewModel.Whitespace = DiffWhitespaceMode.IgnoreAll;
        viewModel.WordDiff = false;
        viewModel.SyntaxHighlighting = false;
        viewModel.LargeThresholdLines = 5000;
        viewModel.CodeFont = "Consolas";
        viewModel.CodeFontSize = 15;
        viewModel.TabWidth = 8;
        viewModel.ShowWhitespace = true;
        await viewModel.SaveAsync();

        var saved = Saved<DiffSettings>();
        Assert.Equal(DiffViewMode.Inline, saved.Mode);
        Assert.Equal(DiffOptions.FullFileContext, saved.ContextLines);
        Assert.Equal(DiffWhitespaceMode.IgnoreAll, saved.Whitespace);
        Assert.False(saved.WordDiff);
        Assert.False(saved.SyntaxHighlighting);
        Assert.Equal(5000, saved.LargeThresholdLines);
        Assert.Equal("Consolas", saved.CodeFontFamily);
        Assert.Equal(15, saved.CodeFontSize);
        Assert.Equal(8, saved.TabWidth);
        Assert.True(saved.ShowWhitespace);
    }

    [Fact]
    public async Task EveryGitValue_IsSavedWhenTheDialogIsSaved_AndBlankMeansNone()
    {
        viewModel.AutoFetchMinutes = 15;
        viewModel.PullDefault = SyncPullMode.Rebase;
        viewModel.PruneOnFetch = false;
        viewModel.ExternalDiffTool = "code --diff";
        viewModel.ExternalMergeTool = "  ";
        await viewModel.SaveAsync();

        var saved = Saved<SettingsGit>();
        Assert.Equal(15, saved.AutoFetchMinutes);
        Assert.Equal(SyncPullMode.Rebase, saved.PullDefault);
        Assert.False(saved.PruneOnFetch);
        Assert.Equal("code --diff", saved.ExternalDiffTool);
        Assert.Null(saved.ExternalMergeTool);
    }

    [Fact]
    public async Task WritingTheCommitGraph_IsOnByDefault_AndTheToggleIsSavedWithTheDialog()
    {
        Assert.True(viewModel.WriteCommitGraph);

        viewModel.WriteCommitGraph = false;
        await viewModel.SaveAsync();

        Assert.False(Saved<HistorySettings>().WriteCommitGraph);
        viewModel.WriteCommitGraph = true;
        await viewModel.SaveAsync();
        Assert.True(Saved<HistorySettings>().WriteCommitGraph);
    }

    [Fact]
    public void TheCommitGraphToggle_StartsFromTheSavedValue()
    {
        host.Settings.Store.Update<HistorySettings>(current => current with { WriteCommitGraph = false });

        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));

        Assert.False(fresh.WriteCommitGraph);
    }

    [Fact]
    public async Task SavingTheCommitGraphToggle_KeepsTheOtherHistorySettings()
    {
        host.Settings.Store.Update<HistorySettings>(current => current with { DefaultView = HistoryViewKind.Graph, Scope = HistoryScopeKind.AllRefs });

        viewModel.WriteCommitGraph = false;
        await viewModel.SaveAsync();

        var saved = Saved<HistorySettings>();
        Assert.False(saved.WriteCommitGraph);
        Assert.Equal(HistoryViewKind.Graph, saved.DefaultView);
        Assert.Equal(HistoryScopeKind.AllRefs, saved.Scope);
    }

    [Fact]
    public async Task TheSearchShortcut_IsCtrlSpace_UntilAnotherIsRecorded_AndIsWrittenOnlyWhenTheDialogIsSaved()
    {
        Assert.Equal("Ctrl+Space", viewModel.SearchHotkey);
        Assert.StartsWith("Opens search from anywhere in the window", viewModel.SearchHotkeyDescription, StringComparison.Ordinal);

        viewModel.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(Key.K, ModifierKeys.Control | ModifierKeys.Shift));

        Assert.Equal("Ctrl+Shift+K", viewModel.SearchHotkey);
        Assert.Null(Saved<PaletteSettings>().SearchHotkey);
        await viewModel.SaveAsync();
        Assert.Equal("Ctrl+Shift+K", Saved<PaletteSettings>().SearchHotkey);
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));
        Assert.Equal("Ctrl+Shift+K", fresh.SearchHotkey);
    }

    [Fact]
    public void AModifierAlone_IsIgnored_WhileTheRecorderWaitsForTheKey()
    {
        viewModel.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(Key.LeftCtrl, ModifierKeys.Control));

        Assert.Equal("Ctrl+Space", viewModel.SearchHotkey);
        Assert.StartsWith("Opens search", viewModel.SearchHotkeyDescription, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Key.P, ModifierKeys.Control, "Ctrl+P is already the shortcut of another command")]
    [InlineData(Key.Escape, ModifierKeys.None, "Esc keeps its usual job")]
    [InlineData(Key.K, ModifierKeys.None, "K needs Ctrl or Alt, or use an F-key")]
    public void ACombinationThatCannotOpenSearch_IsRefused_AndTheRowSaysWhy(Key key, ModifierKeys modifiers, string reason)
    {
        viewModel.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(Key.F6, ModifierKeys.None));

        viewModel.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(key, modifiers));

        Assert.Equal("F6", viewModel.SearchHotkey);
        Assert.Equal(reason, viewModel.SearchHotkeyDescription);

        viewModel.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(Key.K, ModifierKeys.Alt));
        Assert.Equal("Alt+K", viewModel.SearchHotkey);
        Assert.StartsWith("Opens search", viewModel.SearchHotkeyDescription, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_PutsCtrlSpaceBack_AndSavesItAsTheDefault()
    {
        host.Settings.Store.Update<PaletteSettings>(current => current with { SearchHotkey = "Alt+K", RecentCommandIds = ["shell.pull"] });
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));
        Assert.Equal("Alt+K", fresh.SearchHotkey);
        fresh.RecordSearchHotkeyCommand.Execute(new SettingsKeyPress(Key.P, ModifierKeys.Control));

        fresh.ResetSearchHotkeyCommand.Execute(null);
        await fresh.SaveAsync();

        Assert.Equal("Ctrl+Space", fresh.SearchHotkey);
        Assert.StartsWith("Opens search", fresh.SearchHotkeyDescription, StringComparison.Ordinal);
        Assert.Null(Saved<PaletteSettings>().SearchHotkey);
        Assert.Equal(["shell.pull"], Saved<PaletteSettings>().RecentCommandIds);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("Ctrl+P")]
    [InlineData("Space")]
    public void AStoredShortcutThatCannotOpenSearch_ShowsAsCtrlSpace(string stored)
    {
        host.Settings.Store.Update<PaletteSettings>(current => current with { SearchHotkey = stored });

        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));

        Assert.Equal("Ctrl+Space", fresh.SearchHotkey);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 300 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private async Task<string> GlobalGpgSignAsync()
    {
        var request = GitRequest.Read(Path.GetTempPath(), "config", "--global", "--get", "commit.gpgsign") with { AcceptedExitCodes = [1] };
        return (await context.Clients.Unscoped.RunAsync(request, CancellationToken.None)).StdoutText.Trim();
    }

    [Fact]
    public async Task TheSigningToggle_ShowsWhatTheGlobalGitConfigSays()
    {
        await context.Clients.Unscoped.RunAsync(GitRequest.Write(Path.GetTempPath(), "config", "--global", "commit.gpgsign", "true"), CancellationToken.None);

        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(context.Clients));

        await WaitForAsync(() => fresh.SignCommits);
    }

    [Fact]
    public async Task TheSigningToggle_WritesCommitGpgsignToTheGlobalConfig_WhenTheDialogIsSaved_BothWays()
    {
        viewModel.SignCommits = true;
        Assert.NotEqual("true", await GlobalGpgSignAsync());
        await viewModel.SaveAsync();
        Assert.Equal("true", await GlobalGpgSignAsync());

        viewModel.SignCommits = false;
        await viewModel.SaveAsync();
        Assert.Equal("false", await GlobalGpgSignAsync());
    }

    [Fact]
    public async Task AToggleFlippedWhileGitIsStillAnswering_IsNotUndoneByTheAnswer()
    {
        var git = new GatedReadGit();
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(git));

        fresh.SignCommits = true;
        git.ReleaseRead();
        await git.ReadAnswered;

        // The answer is applied on a later turn; a wrong apply shows within this pause, a slow machine only makes the pause pass.
        await Task.Delay(AnswerSettlePause);

        Assert.True(fresh.SignCommits);
    }

    [Fact]
    public async Task WhenGitRefusesToWrite_TheToggleGoesBack_AndTheReasonComesBackAsAProblem()
    {
        var failing = new Shell.FakeGitClient { FailWith = new GitError(["config"], 255, "error: could not lock config file") };
        var fresh = new SettingsViewModel(host.Settings.Store, host.Theme, host.Motion, context.GitEnv, new SettingsGitApplier(host.Settings.Store, context.GitEnv, context.Clients), host.Files, new SettingsGitSigningConfig(failing));
        await WaitForAsync(() => fresh.SigningDescription.Contains("could not be read", StringComparison.Ordinal));

        fresh.SignCommits = true;
        var problems = await fresh.SaveAsync();

        Assert.False(fresh.SignCommits);
        Assert.Contains(problems, problem => problem.Contains("could not lock config file", StringComparison.Ordinal));
        Assert.Contains("could not be changed", fresh.SigningDescription);
    }

    [Fact]
    public async Task ABlankGitPath_MeansAutoDetect()
    {
        viewModel.GitPath = @"C:\tools\git.exe";
        await viewModel.SaveAsync();
        Assert.Equal(@"C:\tools\git.exe", Saved<SettingsGit>().GitPath);

        viewModel.UseAutoDetectedGitCommand.Execute(null);
        await viewModel.SaveAsync();

        Assert.Null(Saved<SettingsGit>().GitPath);
        Assert.Equal(string.Empty, viewModel.GitPath);
    }

    [Fact]
    public void BrowsingForGit_PutsThePickedFileInThePathBox()
    {
        host.Files.File = @"C:\Program Files\Git\cmd\git.exe";

        viewModel.BrowseGitCommand.Execute(null);

        Assert.Equal(@"C:\Program Files\Git\cmd\git.exe", viewModel.GitPath);
    }

    [Fact]
    public void TheDetectedGit_ShowsItsVersion_AndGitLfs()
    {
        Assert.Matches(@" · \d", viewModel.GitStatus);
        Assert.StartsWith("git lfs", viewModel.LfsStatus);
    }

    [Fact]
    public async Task ProtectedBranches_AreSavedAsAList_AndTheConfirmTogglesFollow()
    {
        viewModel.ProtectedPatterns = "main; release-*,  hotfix/*\n";
        viewModel.ConfirmDiscard = false;
        viewModel.ConfirmClean = false;
        viewModel.ConfirmDeleteBranch = false;
        viewModel.ConfirmDeleteRemoteRef = false;
        viewModel.ConfirmForcePush = false;
        viewModel.ConfirmDropStash = false;
        await viewModel.SaveAsync();

        var saved = Saved<SafetySettings>();
        Assert.Equal(["main", "release-*", "hotfix/*"], saved.ProtectedBranchPatterns);
        Assert.False(saved.ConfirmDiscard);
        Assert.False(saved.ConfirmClean);
        Assert.False(saved.ConfirmDeleteBranch);
        Assert.False(saved.ConfirmDeleteRemoteRef);
        Assert.False(saved.ConfirmForcePush);
        Assert.False(saved.ConfirmDropStash);
    }

    [Fact]
    public void TheHardResetConfirmation_CannotBeTurnedOff()
    {
        Assert.True(viewModel.HardResetAlwaysAsks);
        Assert.Null(typeof(SafetySettings).GetProperty("ConfirmHardReset"));
    }

    [Fact]
    public async Task ChangingTheTheme_GoesThroughTheThemeService_WhenTheDialogIsSaved()
    {
        viewModel.SelectedTheme = ThemePreference.Dark;
        await viewModel.SaveAsync();

        Assert.Equal(ThemePreference.Dark, host.Theme.Preference);
    }

    [Fact]
    public void TheChoices_CoverEveryPublishedOption()
    {
        Assert.Equal([0, 5, 15, 30], viewModel.AutoFetchChoices.Select(choice => choice.Value));
        Assert.Equal([SyncPullMode.FfOnly, SyncPullMode.Merge, SyncPullMode.Rebase], viewModel.PullChoices.Select(choice => choice.Value));
        Assert.Equal([3, 10, 25, DiffOptions.FullFileContext], viewModel.ContextChoices.Select(choice => choice.Value));
        Assert.Equal(3, viewModel.Themes.Count);
        Assert.NotEmpty(viewModel.FontFamilies);
    }

    [Theory]
    [InlineData("a,b", new[] { "a", "b" })]
    [InlineData(" a ; b\r\nc ", new[] { "a", "b", "c" })]
    [InlineData("", new string[0])]
    public void ParsePatterns_SplitsOnCommasSemicolonsAndLines(string text, string[] expected)
    {
        Assert.Equal(expected, SettingsViewModel.ParsePatterns(text));
    }
}

/// <summary>A git client whose first request, the read of the signing setting, answers "false" only when released.</summary>
internal sealed class GatedReadGit : IGitClient, IGitClientFactory
{
    private readonly TaskCompletionSource firstRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource readAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<GitRequest> Requests { get; } = [];

    public IGitClient Unscoped => this;

    public Task ReadAnswered => readAnswered.Task;

    public void ReleaseRead()
    {
        firstRequest.TrySetResult();
    }

    public IGitClient For(RepoContext repo) => this;

    public async Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Requests.Count == 1)
        {
            await firstRequest.Task;
            readAnswered.TrySetResult();
            return new GitResult(0, System.Text.Encoding.UTF8.GetBytes("false"), string.Empty, TimeSpan.Zero);
        }

        return new GitResult(0, Array.Empty<byte>(), string.Empty, TimeSpan.Zero);
    }

    public IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
