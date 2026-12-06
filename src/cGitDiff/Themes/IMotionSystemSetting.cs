namespace cGitDiff.Themes;

/// <summary>The Windows "Animation effects" setting, behind an interface so tests can fake it.</summary>
public interface IMotionSystemSetting
{
    event EventHandler? Changed;

    bool AnimationsEnabled { get; }
}
