namespace cGitDiff.Settings;

/// <summary>One choice of a drop-down in the Settings window: the stored value and the words the user reads.</summary>
public sealed record SettingsOption<T>(T Value, string Label);
