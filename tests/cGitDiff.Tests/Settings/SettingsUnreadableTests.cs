using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Settings;

public sealed class SettingsUnreadableTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("settings-unreadable");
    private readonly List<SettingsUnreadableNotice> notices = [];

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    private SettingsHolder Open(string json)
    {
        File.WriteAllText(Path.Combine(folder, "settings.json"), json);
        var holder = new SettingsHolder(folder);
        holder.Store.Unreadable += (_, notice) => notices.Add(notice);
        return holder;
    }

    [Fact]
    public void ABadEnumName_CostsOnlyThatValue_NotTheRecentListNextToIt()
    {
        using var holder = Open("""{ "ShellSettings": { "Theme": "Neon", "RecentRepositories": [ { "Path": "C:\\work\\app", "LastOpened": "2026-01-01T00:00:00+00:00" } ] } }""");

        var shell = holder.Store.Get<ShellSettings>();

        Assert.Equal(ThemePreference.System, shell.Theme);
        Assert.Equal(@"C:\work\app", Assert.Single(shell.RecentRepositories).Path);
    }

    [Fact]
    public void TheUserIsTold_OnceWithTheNameOfWhatWasLost_AndTheOriginalIsKeptAside()
    {
        using var holder = Open("""{ "ShellSettings": { "Theme": "Neon" } }""");

        holder.Store.Get<ShellSettings>();
        holder.Store.Get<ShellSettings>();

        var notice = Assert.Single(notices);
        Assert.Equal("ShellSettings", notice.Section);
        Assert.Equal(["Theme"], notice.Properties);
        Assert.NotNull(notice.BackupPath);
        Assert.Contains("Neon", File.ReadAllText(notice.BackupPath!));
        Assert.Contains("Theme in ShellSettings", notice.Describe());
        Assert.Contains(notice.BackupPath!, notice.Describe());
    }

    [Fact]
    public void ASectionThatIsNotAnObject_ResetsToTheDefaults_AndIsReportedAndKept()
    {
        using var holder = Open("""{ "ShellSettings": 5, "DiffSettings": { "ContextLines": 25 } }""");

        var shell = holder.Store.Get<ShellSettings>();

        Assert.Equal(ThemePreference.System, shell.Theme);
        Assert.Equal(25, holder.Store.Get<cGitDiff.Diff.DiffSettings>().ContextLines);
        var notice = Assert.Single(notices);
        Assert.Empty(notice.Properties);
        Assert.Equal("5", File.ReadAllText(notice.BackupPath!).Trim());
    }

    [Fact]
    public void AnUnreadableFile_IsReportedWithWhereItWentToo()
    {
        using var holder = Open("{ this is not json");

        holder.Store.Get<ShellSettings>();

        var notice = Assert.Single(notices);
        Assert.Equal(SettingsUnreadableNotice.WholeFile, notice.Section);
        Assert.True(File.Exists(notice.BackupPath));
        Assert.Contains("could not be read", notice.Describe());
    }

    [Fact]
    public void ARecordThatWasSalvaged_IsWrittenBackWithoutTheLostValueButWithEverythingElse()
    {
        using var holder = Open("""{ "ShellSettings": { "Theme": "Neon", "RecentRepositories": [ { "Path": "C:\\a", "LastOpened": "2026-01-01T00:00:00+00:00" } ] } }""");

        holder.Store.Update<ShellSettings>(current => current with { Theme = ThemePreference.Dark });
        holder.Store.Flush();

        var written = File.ReadAllText(holder.FilePath);
        Assert.Contains("C:\\\\a", written);
        Assert.DoesNotContain("Neon", written);
        Assert.Contains("Neon", File.ReadAllText(Assert.Single(notices).BackupPath!));
    }

    [Fact]
    public async Task AHandlerOfTheNotice_MayUseTheStoreWithoutDeadlocking()
    {
        using var holder = Open("""{ "ShellSettings": { "Theme": "Neon" } }""");
        holder.Store.Unreadable += (_, _) => holder.Store.Update<cGitDiff.Diff.DiffSettings>(current => current with { TabWidth = 2 });

        var read = Task.Run(() => holder.Store.Get<ShellSettings>());

        Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.Equal(2, holder.Store.Get<cGitDiff.Diff.DiffSettings>().TabWidth);
    }

    [Fact]
    public void ReadableSettings_RaiseNothing()
    {
        using var holder = Open("""{ "ShellSettings": { "Theme": "Dark" } }""");

        Assert.Equal(ThemePreference.Dark, holder.Store.Get<ShellSettings>().Theme);
        Assert.Empty(notices);
    }
}
