using System.ComponentModel;

namespace cGitDiff.AppModes;

/// <summary>Tells every slice whether its commands are available; bind IsEnabled to IsNormal and the tooltip to DisabledReason.</summary>
public interface IAppModeGate : INotifyPropertyChanged
{
    event EventHandler? ModeChanged;

    AppMode Mode { get; }

    bool IsNormal { get; }

    /// <summary>The tooltip for a disabled control, or null while the mode is Normal.</summary>
    string? DisabledReason { get; }

    /// <summary>Switches the mode; only the bisect feature calls this.</summary>
    void SetMode(AppMode mode);
}
