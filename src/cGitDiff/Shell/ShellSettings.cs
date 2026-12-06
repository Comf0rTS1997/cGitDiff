using cGitDiff.Themes;

namespace cGitDiff.Shell;

/// <summary>Window-level settings: theme, animations and recent repositories.</summary>
public sealed record ShellSettings
{
    public const int MaxRecentRepositories = 15;

    public ThemePreference Theme { get; init; } = ThemePreference.System;

    public MotionPreference Animations { get; init; } = MotionPreference.On;

    public IReadOnlyList<ShellRecentRepository> RecentRepositories { get; init; } = [];

    /// <summary>Moves the repository to the top of the recent list, without duplicates, within the cap.</summary>
    public ShellSettings WithRecent(string path, DateTimeOffset openedAt)
    {
        var others = RecentRepositories.Where(recent => !string.Equals(recent.Path, path, StringComparison.OrdinalIgnoreCase));
        var updated = new[] { new ShellRecentRepository(path, openedAt) }.Concat(others).Take(MaxRecentRepositories).ToList();
        return this with { RecentRepositories = updated };
    }
}

/// <summary>A repository the user opened, shown in the menu and on the welcome page.</summary>
public sealed record ShellRecentRepository(string Path, DateTimeOffset LastOpened);

/// <summary>Position, size and state of a window in device-independent units.</summary>
public sealed record ShellWindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximized);
