using System.ComponentModel;
using System.Reflection;
using System.Windows;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Themes;

/// <summary>The adapter of the Windows setting tells its listeners about the animation setting and about nothing else.</summary>
[Collection(WpfCollection.Name)]
public sealed class MotionSystemSettingTests
{
    private const string OtherProperty = "HighContrast";
    private const string InvalidateCacheName = "InvalidateCache";
    private const string StaticEventFieldName = "StaticPropertyChanged";
    private const int SetClientAreaAnimation = 0x1043;

    private readonly WpfAppFixture wpf;

    public MotionSystemSettingTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    // WPF's own path for a Windows settings change; it raises its static event only for a value that was read before.
    private static void ChangeWindowsSetting()
    {
        _ = SystemParameters.ClientAreaAnimation;
        MethodInfo? invalidate = typeof(SystemParameters).GetMethod(InvalidateCacheName, BindingFlags.NonPublic | BindingFlags.Static, [typeof(int)]);

        Assert.NotNull(invalidate);
        Assert.True((bool)invalidate.Invoke(null, [SetClientAreaAnimation])!, "WPF did not take the animation setting change.");
    }

    private static bool IsListeningToWpf(MotionSystemSetting setting)
    {
        FieldInfo? field = typeof(SystemParameters).GetField(StaticEventFieldName, BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(field);
        return field.GetValue(null) is Delegate handlers && handlers.GetInvocationList().Any(handler => ReferenceEquals(handler.Target, setting));
    }

    [Fact]
    public Task A_change_of_the_animation_effects_reaches_the_listeners_and_a_change_of_anything_else_does_not() => wpf.RunAsync(() =>
    {
        var setting = new MotionSystemSetting();
        var heard = 0;
        EventHandler listener = (_, _) => heard++;
        setting.Changed += listener;

        setting.OnStaticPropertyChanged(null, new PropertyChangedEventArgs(OtherProperty));

        Assert.Equal(0, heard);

        setting.OnStaticPropertyChanged(null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));

        Assert.Equal(1, heard);

        setting.Changed -= listener;
        setting.OnStaticPropertyChanged(null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));

        Assert.Equal(1, heard);
    });

    [Fact]
    public Task A_change_of_the_windows_animation_effects_reaches_the_listeners_through_wpf_until_the_last_one_leaves() => wpf.RunAsync(() =>
    {
        var setting = new MotionSystemSetting();
        var heard = 0;
        EventHandler listener = (_, _) => heard++;

        Assert.False(IsListeningToWpf(setting));

        setting.Changed += listener;
        ChangeWindowsSetting();

        Assert.True(IsListeningToWpf(setting));
        Assert.Equal(1, heard);

        setting.Changed -= listener;
        ChangeWindowsSetting();

        Assert.False(IsListeningToWpf(setting));
        Assert.Equal(1, heard);
    });
}
