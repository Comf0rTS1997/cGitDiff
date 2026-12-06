using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Settings;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const string ContextInactiveReason = "Context applies when unchanged regions are collapsed";

    /// <summary>Starts following the Diff settings; the view calls it when it loads, so a view model nobody shows holds no subscription.</summary>
    public void AttachToSettings()
    {
        if (settings is null)
        {
            return;
        }

        settings.Changed -= OnSettingsChanged;
        settings.Changed += OnSettingsChanged;
        SyncFromSettings();
    }

    public void DetachFromSettings()
    {
        if (settings is not null)
        {
            settings.Changed -= OnSettingsChanged;
        }
    }

    /// <summary>The view calls this when it loads: follow the settings and become the diff that F7 and the palette act on.</summary>
    public void OnViewLoaded()
    {
        AttachToSettings();
        activeView?.Activate(this);
    }

    public void OnViewFocused()
    {
        activeView?.Activate(this);
    }

    public void OnViewUnloaded()
    {
        DetachFromSettings();
        activeView?.Deactivate(this);
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Affects<DiffSettings>())
        {
            SyncFromSettings();
        }
    }

    private void SyncFromSettings()
    {
        if (settings is null)
        {
            return;
        }

        DiffSettings current = settings.Get<DiffSettings>();
        bool defaultChanged = appliedCollapse != current.CollapseUnchanged;
        appliedCollapse = current.CollapseUnchanged;
        DisplaySettings = current;
        Mode = current.Mode;
        Options = current.ToOptions();

        if (defaultChanged)
        {
            ChooseWholeFile(!current.CollapseUnchanged);
        }
    }

    [RelayCommand]
    private void SetMode(DiffViewMode newMode)
    {
        Mode = newMode;
        settings?.Update<DiffSettings>(current => current with { Mode = newMode });
    }

    [RelayCommand]
    private void SetWhitespace(DiffWhitespaceMode whitespace)
    {
        Options = Options with { Whitespace = whitespace };
        settings?.Update<DiffSettings>(current => current with { Whitespace = whitespace });
    }

    [RelayCommand]
    private void ToggleWordDiff()
    {
        settings?.Update<DiffSettings>(current => current with { WordDiff = !current.WordDiff });
    }

    [RelayCommand]
    private void ToggleSyntax()
    {
        settings?.Update<DiffSettings>(current => current with { SyntaxHighlighting = !current.SyntaxHighlighting });
    }

    [RelayCommand]
    private void SetContext(int contextLines)
    {
        Options = Options with { ContextLines = contextLines };
        settings?.Update<DiffSettings>(current => current with { ContextLines = contextLines });
    }

    partial void OnModeChanged(DiffViewMode value)
    {
        OnPropertyChanged(nameof(IsInline));
        OnPropertyChanged(nameof(IsSplit));
        RebuildDocument();
    }

    partial void OnOptionsChanged(DiffOptions value)
    {
        OnPropertyChanged(nameof(WhitespaceLabel));
        OnPropertyChanged(nameof(IsWhitespaceIgnored));
        OnPropertyChanged(nameof(WhitespaceToolTip));
        OnPropertyChanged(nameof(ContextLabel));
        OnPropertyChanged(nameof(ContextToolTip));

        if (Location is not null)
        {
            ReloadCommand.Execute(null);
        }
    }

    public bool IsInline => Mode == DiffViewMode.Inline;

    public bool IsSplit => Mode == DiffViewMode.Split;

    public string WhitespaceLabel => "Ignore whitespace";

    /// <summary>True when any whitespace is ignored, which the header shows as a check beside the label.</summary>
    public bool IsWhitespaceIgnored => Options.Whitespace != DiffWhitespaceMode.Show;

    public string WhitespaceToolTip => Options.Whitespace switch
    {
        DiffWhitespaceMode.IgnoreChanges => "Ignore whitespace: changes in the amount of whitespace are ignored",
        DiffWhitespaceMode.IgnoreAll => "Ignore whitespace: all whitespace is ignored",
        _ => "Ignore whitespace: every change is shown",
    };

    public string ContextLabel => Options.ContextLines == DiffOptions.FullFileContext ? "Context: full" : $"Context: {Options.ContextLines}";

    /// <summary>False while the whole file is shown, because there are no unchanged regions left to cut down.</summary>
    public bool IsContextActive => !IsWholeFile;

    public string ContextToolTip => IsContextActive ? $"{ContextLabel}: unchanged lines shown around a change" : ContextInactiveReason;

    /// <summary>True when the view can reload the diff itself, so the whitespace and context menus have an effect.</summary>
    public bool CanReload => Location is not null && diffs is not null;
}
