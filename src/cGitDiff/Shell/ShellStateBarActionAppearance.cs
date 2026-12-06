namespace cGitDiff.Shell;

/// <summary>How a state bar button is drawn.</summary>
public enum ShellStateBarActionAppearance
{
    /// <summary>A plain button.</summary>
    Default,

    /// <summary>The step the user most likely wants next, drawn in the accent colour.</summary>
    Accent,

    /// <summary>A minor step, drawn without a fill.</summary>
    Subtle,
}
