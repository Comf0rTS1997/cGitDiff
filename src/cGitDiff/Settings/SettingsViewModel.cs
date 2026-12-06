using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Sync;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Palette;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Shell;
using cGitDiff.Themes;

namespace cGitDiff.Settings;

/// <summary>The Settings dialog: values are edited here and written when the dialog is saved.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const string GitNotFoundText = "Git was not found";
    private const string GitPickerTitle = "Choose git.exe";
    private const string GitPickerFilter = "git.exe|git.exe|All files|*.*";
    private const string NotInstalledText = "not installed";
    private const string PatternJoiner = ", ";
    private const string SigningHelp = "Sign every commit with your GPG or SSH key (commit.gpgsign)";
    private const string SigningReadFailedFormat = "The global git config could not be read: {0}";
    private const string SigningWriteFailedFormat = "The global git config could not be changed: {0}";
    private const string SearchHotkeyHelp = "Opens search from anywhere in the window. Click the box and press new keys.";

    private static readonly char[] PatternSeparators = [',', ';', '\n', '\r'];

    private readonly ISettingsStore settings;
    private readonly IThemeService theme;
    private readonly IMotionService motion;
    private readonly GitEnvironment git;
    private readonly SettingsGitApplier gitApplier;
    private readonly IPlatformFileDialogService files;
    private readonly SettingsGitSigningConfig signing;
    private bool signingLoading;
    private bool signingChosen;
    private string savedGitPath = string.Empty;

    [ObservableProperty]
    private ThemePreference selectedTheme;

    [ObservableProperty]
    private MotionPreference selectedAnimations;

    [ObservableProperty]
    private string searchHotkey = string.Empty;

    [ObservableProperty]
    private string searchHotkeyDescription = SearchHotkeyHelp;

    [ObservableProperty]
    private string? codeFont;

    [ObservableProperty]
    private double codeFontSize;

    [ObservableProperty]
    private double tabWidth;

    [ObservableProperty]
    private bool showWhitespace;

    [ObservableProperty]
    private DiffViewMode diffMode;

    [ObservableProperty]
    private int contextLines;

    [ObservableProperty]
    private bool collapseUnchanged;

    [ObservableProperty]
    private DiffWhitespaceMode whitespace;

    [ObservableProperty]
    private bool wordDiff;

    [ObservableProperty]
    private bool syntaxHighlighting;

    [ObservableProperty]
    private double largeThresholdLines;

    [ObservableProperty]
    private string gitPath = string.Empty;

    [ObservableProperty]
    private string gitStatus = string.Empty;

    [ObservableProperty]
    private string lfsStatus = string.Empty;

    [ObservableProperty]
    private int autoFetchMinutes;

    [ObservableProperty]
    private SyncPullMode pullDefault;

    [ObservableProperty]
    private bool pruneOnFetch;

    [ObservableProperty]
    private bool signCommits;

    [ObservableProperty]
    private string signingDescription = SigningHelp;

    [ObservableProperty]
    private bool writeCommitGraph;

    [ObservableProperty]
    private string externalDiffTool = string.Empty;

    [ObservableProperty]
    private string externalMergeTool = string.Empty;

    [ObservableProperty]
    private string protectedPatterns = string.Empty;

    [ObservableProperty]
    private bool confirmDiscard;

    [ObservableProperty]
    private bool confirmClean;

    [ObservableProperty]
    private bool confirmDeleteBranch;

    [ObservableProperty]
    private bool confirmForcePush;

    [ObservableProperty]
    private bool confirmDropStash;

    [ObservableProperty]
    private bool confirmDeleteRemoteRef;

    public SettingsViewModel(ISettingsStore settings, IThemeService theme, IMotionService motion, GitEnvironment git, SettingsGitApplier gitApplier, IPlatformFileDialogService files, SettingsGitSigningConfig signing)
    {
        this.settings = settings;
        this.theme = theme;
        this.motion = motion;
        this.git = git;
        this.gitApplier = gitApplier;
        this.files = files;
        this.signing = signing;
        Load();
        _ = LoadSigningAsync();
    }

    public IReadOnlyList<SettingsOption<ThemePreference>> Themes { get; } =
    [
        new(ThemePreference.System, "Use system setting"),
        new(ThemePreference.Light, "Light"),
        new(ThemePreference.Dark, "Dark"),
    ];

    public IReadOnlyList<SettingsOption<MotionPreference>> AnimationChoices { get; } =
    [
        new(MotionPreference.On, "On"),
        new(MotionPreference.System, "Use system setting"),
        new(MotionPreference.Off, "Off"),
    ];

    public IReadOnlyList<SettingsOption<DiffViewMode>> DiffModes { get; } =
    [
        new(DiffViewMode.Split, "Side by side"),
        new(DiffViewMode.Inline, "Inline"),
    ];

    public IReadOnlyList<SettingsOption<int>> ContextChoices { get; } =
    [
        new(3, "3 lines"),
        new(10, "10 lines"),
        new(25, "25 lines"),
        new(DiffOptions.FullFileContext, "Whole file"),
    ];

    public IReadOnlyList<SettingsOption<DiffWhitespaceMode>> WhitespaceChoices { get; } =
    [
        new(DiffWhitespaceMode.Show, "Do not ignore"),
        new(DiffWhitespaceMode.IgnoreChanges, "Ignore space changes"),
        new(DiffWhitespaceMode.IgnoreAll, "Ignore all whitespace"),
    ];

    public IReadOnlyList<SettingsOption<int>> AutoFetchChoices { get; } =
    [
        new(0, "Off"),
        new(5, "Every 5 minutes"),
        new(15, "Every 15 minutes"),
        new(30, "Every 30 minutes"),
    ];

    public IReadOnlyList<SettingsOption<SyncPullMode>> PullChoices { get; } =
    [
        new(SyncPullMode.FfOnly, "Fast-forward only"),
        new(SyncPullMode.Merge, "Merge"),
        new(SyncPullMode.Rebase, "Rebase"),
    ];

    /// <summary>The installed font families, for the code font list.</summary>
    public IReadOnlyList<string> FontFamilies { get; } = System.Windows.Media.Fonts.SystemFontFamilies
        .Select(family => family.Source)
        .Order(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>A hard reset always asks, so its switch is shown on and cannot be turned off.</summary>
    public bool HardResetAlwaysAsks => true;

    /// <summary>The patterns of the text box, split on commas, semicolons and line breaks, without blanks.</summary>
    public static IReadOnlyList<string> ParsePatterns(string text)
    {
        return text.Split(PatternSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    [RelayCommand]
    private void BrowseGit()
    {
        var picked = files.PickFileToOpen(GitPickerTitle, GitPickerFilter);
        if (picked is not null)
        {
            GitPath = picked;
        }
    }

    [RelayCommand]
    private void UseAutoDetectedGit()
    {
        GitPath = string.Empty;
    }

    /// <summary>Takes a combination pressed in the recorder, or keeps the current one and says why not.</summary>
    [RelayCommand]
    private void RecordSearchHotkey(SettingsKeyPress press)
    {
        // A modifier alone starts a combination, so the recorder waits for the key that finishes it.
        if (PaletteSearchHotkeyRules.IsModifierOnly(press.Key))
        {
            return;
        }

        if (PaletteSearchHotkeyRules.Problem(press.Key, press.Modifiers) is { } problem)
        {
            SearchHotkeyDescription = problem;
            return;
        }

        SearchHotkey = PaletteGestureText.Format(press.Key, press.Modifiers);
        SearchHotkeyDescription = SearchHotkeyHelp;
    }

    [RelayCommand]
    private void ResetSearchHotkey()
    {
        SearchHotkey = PaletteSearchHotkeyRules.DefaultText;
        SearchHotkeyDescription = SearchHotkeyHelp;
    }

    /// <summary>Writes every edited value; the problems found on the way, such as a refused git config write, come back as texts for the user.</summary>
    public async Task<IReadOnlyList<string>> SaveAsync()
    {
        settings.Update<DiffSettings>(current => current with
        {
            CodeFontFamily = UsesDefaultCodeFont() ? null : CodeFont,
            CodeFontSize = CodeFontSize,
            TabWidth = (int)TabWidth,
            ShowWhitespace = ShowWhitespace,
            Mode = DiffMode,
            ContextLines = ContextLines,
            CollapseUnchanged = CollapseUnchanged,
            Whitespace = Whitespace,
            WordDiff = WordDiff,
            SyntaxHighlighting = SyntaxHighlighting,
            LargeThresholdLines = (int)LargeThresholdLines,
        });
        settings.Update<SettingsGit>(current => current with
        {
            GitPath = NullIfBlank(GitPath),
            AutoFetchMinutes = AutoFetchMinutes,
            PullDefault = PullDefault,
            PruneOnFetch = PruneOnFetch,
            ExternalDiffTool = NullIfBlank(ExternalDiffTool),
            ExternalMergeTool = NullIfBlank(ExternalMergeTool),
        });
        settings.Update<HistorySettings>(current => current with { WriteCommitGraph = WriteCommitGraph });
        settings.Update<PaletteSettings>(current => current with { SearchHotkey = SearchHotkey == PaletteSearchHotkeyRules.DefaultText ? null : SearchHotkey });
        settings.Update<SafetySettings>(current => current with
        {
            ProtectedBranchPatterns = ParsePatterns(ProtectedPatterns),
            ConfirmDiscard = ConfirmDiscard,
            ConfirmClean = ConfirmClean,
            ConfirmDeleteBranch = ConfirmDeleteBranch,
            ConfirmDeleteRemoteRef = ConfirmDeleteRemoteRef,
            ConfirmForcePush = ConfirmForcePush,
            ConfirmDropStash = ConfirmDropStash,
        });
        if (theme.Preference != SelectedTheme)
        {
            theme.SetPreference(SelectedTheme);
        }

        if (motion.Preference != SelectedAnimations)
        {
            motion.SetPreference(SelectedAnimations);
        }

        var problems = new List<string>();
        await SaveGitPathAsync(problems);
        await SaveSigningAsync(problems);
        return problems;
    }

    // The default font is stored as no font, so a change of the default reaches everyone who never chose one.
    private bool UsesDefaultCodeFont()
    {
        return string.IsNullOrWhiteSpace(CodeFont) || string.Equals(CodeFont.Trim(), ThemeCodeFont.DefaultFamilyName, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task SaveGitPathAsync(List<string> problems)
    {
        if (string.Equals(NullIfBlank(GitPath), NullIfBlank(savedGitPath), StringComparison.Ordinal))
        {
            return;
        }

        if (await RefreshGitInfoAsync() is { } problem)
        {
            problems.Add(problem);
        }
    }

    private async Task SaveSigningAsync(List<string> problems)
    {
        if (!signingChosen)
        {
            return;
        }

        await WriteSigningAsync(SignCommits);
        if (SigningDescription != SigningHelp)
        {
            problems.Add(SigningDescription);
        }
    }

    private void Load()
    {
        LoadDiff(settings.Get<DiffSettings>());
        LoadGit(settings.Get<SettingsGit>());
        WriteCommitGraph = settings.Get<HistorySettings>().WriteCommitGraph;
        SearchHotkey = PaletteGestureText.Format(PaletteSearchHotkeyRules.Resolve(settings.Get<PaletteSettings>().SearchHotkey));
        LoadSafety(settings.Get<SafetySettings>());
        SelectedTheme = theme.Preference;
        SelectedAnimations = motion.Preference;
        savedGitPath = GitPath;
        ShowGitInfo();
    }

    private void LoadDiff(DiffSettings diff)
    {
        CodeFont = diff.CodeFontFamily ?? ThemeCodeFont.DefaultFamilyName;
        CodeFontSize = diff.CodeFontSize;
        TabWidth = diff.TabWidth;
        ShowWhitespace = diff.ShowWhitespace;
        DiffMode = diff.Mode;
        ContextLines = diff.ContextLines;
        CollapseUnchanged = diff.CollapseUnchanged;
        Whitespace = diff.Whitespace;
        WordDiff = diff.WordDiff;
        SyntaxHighlighting = diff.SyntaxHighlighting;
        LargeThresholdLines = diff.LargeThresholdLines;
    }

    private void LoadGit(SettingsGit gitSettings)
    {
        GitPath = gitSettings.GitPath ?? string.Empty;
        AutoFetchMinutes = gitSettings.AutoFetchMinutes;
        PullDefault = gitSettings.PullDefault;
        PruneOnFetch = gitSettings.PruneOnFetch;
        ExternalDiffTool = gitSettings.ExternalDiffTool ?? string.Empty;
        ExternalMergeTool = gitSettings.ExternalMergeTool ?? string.Empty;
    }

    private void LoadSafety(SafetySettings safety)
    {
        ProtectedPatterns = string.Join(PatternJoiner, safety.ProtectedBranchPatterns);
        ConfirmDiscard = safety.ConfirmDiscard;
        ConfirmClean = safety.ConfirmClean;
        ConfirmDeleteBranch = safety.ConfirmDeleteBranch;
        ConfirmDeleteRemoteRef = safety.ConfirmDeleteRemoteRef;
        ConfirmForcePush = safety.ConfirmForcePush;
        ConfirmDropStash = safety.ConfirmDropStash;
    }

    // Signing lives in the global git config, so the toggle shows what git says and writes it back there.
    private async Task LoadSigningAsync()
    {
        try
        {
            var enabled = await signing.ReadAsync(CancellationToken.None);

            // A toggle flipped while git was answering is newer than the answer.
            if (!signingChosen)
            {
                SetSigning(enabled);
            }

            SigningDescription = SigningHelp;
        }
        catch (GitError error)
        {
            SigningDescription = string.Format(SigningReadFailedFormat, error.Message);
        }
    }

    private async Task WriteSigningAsync(bool enabled)
    {
        try
        {
            await signing.WriteAsync(enabled, CancellationToken.None);
            SigningDescription = SigningHelp;
        }
        catch (GitError error)
        {
            // Git refused, so the toggle goes back to what the config still says.
            SetSigning(!enabled);
            SigningDescription = string.Format(SigningWriteFailedFormat, error.Message);
        }
    }

    partial void OnSignCommitsChanged(bool value)
    {
        if (!signingLoading)
        {
            signingChosen = true;
        }
    }

    private void SetSigning(bool value)
    {
        signingLoading = true;
        try
        {
            SignCommits = value;
        }
        finally
        {
            signingLoading = false;
        }
    }

    // The text of what went wrong, or null when git answered.
    private async Task<string?> RefreshGitInfoAsync()
    {
        try
        {
            await gitApplier.ProbeAsync(CancellationToken.None);
        }
        catch (GitError error)
        {
            GitStatus = error.Message;
            LfsStatus = string.Empty;
            return error.Message;
        }

        ShowGitInfo();
        return null;
    }

    private void ShowGitInfo()
    {
        try
        {
            GitStatus = git.GitVersion is { } version ? $"{git.GitPath} · {version}" : git.GitPath;
        }
        catch (GitError error)
        {
            GitStatus = $"{GitNotFoundText}: {error.Message}";
        }

        LfsStatus = git.LfsVersion is { } lfs ? $"git lfs {lfs}" : $"git lfs {NotInstalledText}";
    }
}
