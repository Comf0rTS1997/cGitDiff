using cGitDiff.Themes;

namespace cGitDiff.Tests.Themes;

/// <summary>The Windows animation setting, flipped by hand.</summary>
public sealed class MotionFakeSystemSetting : IMotionSystemSetting
{
    public MotionFakeSystemSetting(bool animationsEnabled)
    {
        AnimationsEnabled = animationsEnabled;
    }

    public event EventHandler? Changed;

    public bool AnimationsEnabled { get; set; }

    public bool HasListeners => Changed is not null;

    /// <summary>Flips the setting and tells the listeners, as Windows does.</summary>
    public void Raise(bool animationsEnabled)
    {
        AnimationsEnabled = animationsEnabled;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
