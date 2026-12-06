namespace cGitDiff.Themes;

/// <summary>Answers whether animations play right now and tells the windows when that changes.</summary>
public interface IMotionService
{
    event EventHandler? Changed;

    MotionPreference Preference { get; }

    bool AreAnimationsOn { get; }

    /// <summary>Saves the preference and tells every window.</summary>
    void SetPreference(MotionPreference preference);
}
