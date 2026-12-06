using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Themes;

/// <summary>The one answer to "do animations play now": On ignores Windows, System follows it, Off never plays, and a change reaches the listeners.</summary>
public sealed class MotionServiceTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("motion");

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void On_PlaysWhateverWindowsSays(bool windowsAnimations)
    {
        using var holder = new SettingsHolder(folder);
        var service = new MotionService(holder.Store, new MotionFakeSystemSetting(windowsAnimations));

        Assert.Equal(MotionPreference.On, service.Preference);
        Assert.True(service.AreAnimationsOn);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UseSystemSetting_FollowsWindows_EachTimeItIsAsked(bool windowsAnimations)
    {
        using var holder = new SettingsHolder(folder);
        var windows = new MotionFakeSystemSetting(windowsAnimations);
        var service = new MotionService(holder.Store, windows);

        service.SetPreference(MotionPreference.System);

        Assert.Equal(windowsAnimations, service.AreAnimationsOn);

        windows.AnimationsEnabled = !windowsAnimations;

        Assert.Equal(!windowsAnimations, service.AreAnimationsOn);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Off_NeverPlays_WhateverWindowsSays(bool windowsAnimations)
    {
        using var holder = new SettingsHolder(folder);
        var service = new MotionService(holder.Store, new MotionFakeSystemSetting(windowsAnimations));

        service.SetPreference(MotionPreference.Off);

        Assert.False(service.AreAnimationsOn);
    }

    [Fact]
    public void SettingThePreference_SavesTheRecord_AndTellsTheListenersOncePerSet()
    {
        using var holder = new SettingsHolder(folder);
        var service = new MotionService(holder.Store, new MotionFakeSystemSetting(false));
        var heard = new List<bool>();
        service.Changed += (_, _) => heard.Add(service.AreAnimationsOn);

        service.SetPreference(MotionPreference.Off);
        service.SetPreference(MotionPreference.On);

        Assert.Equal(MotionPreference.On, holder.Store.Get<ShellSettings>().Animations);
        Assert.Equal([false, true], heard);
    }

    [Fact]
    public void ARecordWithoutTheKey_LoadsAsOn_AndTheChoiceIsStoredByName()
    {
        File.WriteAllText(Path.Combine(folder, "settings.json"), """{ "ShellSettings": { "Theme": "Dark" } }""");

        using (var holder = new SettingsHolder(folder))
        {
            var service = new MotionService(holder.Store, new MotionFakeSystemSetting(false));

            Assert.Equal(ThemePreference.Dark, holder.Store.Get<ShellSettings>().Theme);
            Assert.Equal(MotionPreference.On, holder.Store.Get<ShellSettings>().Animations);
            Assert.True(service.AreAnimationsOn);

            service.SetPreference(MotionPreference.System);
            holder.Store.Flush();
        }

        using var reopened = new SettingsHolder(folder);

        Assert.Equal(MotionPreference.System, reopened.Store.Get<ShellSettings>().Animations);
        Assert.Contains("\"System\"", File.ReadAllText(reopened.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void UseSystemSetting_TellsTheListenersWhenWindowsChanges()
    {
        using var holder = new SettingsHolder(folder);
        var windows = new MotionFakeSystemSetting(true);
        using var service = new MotionService(holder.Store, windows);
        service.SetPreference(MotionPreference.System);
        var heard = new List<bool>();
        service.Changed += (_, _) => heard.Add(service.AreAnimationsOn);

        windows.Raise(false);
        windows.Raise(true);

        Assert.Equal([false, true], heard);
    }

    [Theory]
    [InlineData(MotionPreference.On)]
    [InlineData(MotionPreference.Off)]
    public void OnAndOff_HearNothingOfWindows(MotionPreference preference)
    {
        using var holder = new SettingsHolder(folder);
        var windows = new MotionFakeSystemSetting(true);
        using var service = new MotionService(holder.Store, windows);
        service.SetPreference(preference);
        var heard = 0;
        service.Changed += (_, _) => heard++;

        windows.Raise(false);
        windows.Raise(true);

        Assert.Equal(0, heard);
    }

    [Fact]
    public void DisposingTheService_StopsListeningToWindows()
    {
        using var holder = new SettingsHolder(folder);
        var windows = new MotionFakeSystemSetting(true);
        var service = new MotionService(holder.Store, windows);
        service.SetPreference(MotionPreference.System);
        var heard = 0;
        service.Changed += (_, _) => heard++;

        Assert.True(windows.HasListeners);

        service.Dispose();
        windows.Raise(false);

        Assert.False(windows.HasListeners);
        Assert.Equal(0, heard);
    }

    [Fact]
    public void AFreshRecord_DefaultsToOn()
    {
        Assert.Equal(MotionPreference.On, new ShellSettings().Animations);
        Assert.Equal(default(MotionPreference), MotionPreference.On);
    }
}
