using cGitDiff.Settings;
using cGitDiff.Shell;

namespace cGitDiff.Themes;

public sealed class MotionService : IMotionService, IDisposable
{
    private readonly ISettingsStore settings;
    private readonly IMotionSystemSetting system;

    public MotionService(ISettingsStore settings, IMotionSystemSetting system)
    {
        this.settings = settings;
        this.system = system;
        system.Changed += OnSystemChanged;
    }

    public event EventHandler? Changed;

    public MotionPreference Preference => settings.Get<ShellSettings>().Animations;

    public bool AreAnimationsOn => Preference switch
    {
        MotionPreference.On => true,
        MotionPreference.System => system.AnimationsEnabled,
        _ => false,
    };

    public void SetPreference(MotionPreference preference)
    {
        settings.Update<ShellSettings>(current => current with { Animations = preference });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        system.Changed -= OnSystemChanged;
    }

    // Only Use system setting follows Windows, so a change of it means nothing to On and Off.
    private void OnSystemChanged(object? sender, EventArgs e)
    {
        if (Preference == MotionPreference.System)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
