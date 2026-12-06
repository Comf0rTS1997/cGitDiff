using System.ComponentModel;
using System.Windows;

namespace cGitDiff.Themes;

/// <summary>Reads the Windows setting and tells when it changes; the only code that reads it.</summary>
public sealed class MotionSystemSetting : IMotionSystemSetting
{
    private EventHandler? changed;

    // Windows is listened to only while somebody listens here, so the static event never keeps a dropped instance alive.
    public event EventHandler? Changed
    {
        add
        {
            if (changed is null)
            {
                SystemParameters.StaticPropertyChanged += OnStaticPropertyChanged;
            }

            changed += value;
        }

        remove
        {
            changed -= value;

            if (changed is null)
            {
                SystemParameters.StaticPropertyChanged -= OnStaticPropertyChanged;
            }
        }
    }

    public bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;

    internal void OnStaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
        {
            changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
