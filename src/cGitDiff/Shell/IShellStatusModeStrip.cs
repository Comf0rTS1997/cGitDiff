using System.ComponentModel;

namespace cGitDiff.Shell;

/// <summary>A strip that replaces the left side of the status bar while it is active, as bisect does; register it scoped.</summary>
public interface IShellStatusModeStrip : INotifyPropertyChanged
{
    bool IsActive { get; }

    /// <summary>The view model the shell renders with its data template; null while inactive.</summary>
    object? Content { get; }
}
