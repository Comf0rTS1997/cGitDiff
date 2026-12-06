using cGitDiff.Changes;
using cGitDiff.Diff;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Themes;

namespace cGitDiff.Tests.App;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("settings");

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    [Fact]
    public void AMissingFile_GivesDefaultRecords()
    {
        using var holder = new SettingsHolder(folder);

        Assert.Equal(ThemePreference.System, holder.Store.Get<ShellSettings>().Theme);
        Assert.Equal(DiffViewMode.Split, holder.Store.Get<DiffSettings>().Mode);
        Assert.Equal(ChangesCommitMode.Commit, holder.Store.Get<ChangesSettings>().CommitMode);
        Assert.True(holder.Store.Get<SettingsGit>().PruneOnFetch);
        Assert.Contains("release-*", holder.Store.Get<cGitDiff.Safety.SafetySettings>().ProtectedBranchPatterns);
    }

    [Fact]
    public void Update_RaisesChangedForItsRecordTypeOnly_AndSkipsAnUnchangedValue()
    {
        using var holder = new SettingsHolder(folder);
        var changes = new List<Type>();
        holder.Store.Changed += (_, e) => changes.Add(e.RecordType);

        holder.Store.Update<ShellSettings>(current => current with { Theme = ThemePreference.Dark });
        holder.Store.Update<ShellSettings>(current => current with { Theme = ThemePreference.Dark });

        Assert.Equal([typeof(ShellSettings)], changes);
    }

    [Fact]
    public void FlushedRecords_SurviveANewStore_AsReadableJson()
    {
        using (var holder = new SettingsHolder(folder))
        {
            holder.Store.Update<DiffSettings>(current => current with { Mode = DiffViewMode.Inline, ContextLines = 10 });
            holder.Store.Update<ChangesSettings>(current => current with { CommitMode = ChangesCommitMode.CommitAndPush });
            holder.Store.Flush();
        }

        using var reopened = new SettingsHolder(folder);

        Assert.Equal(DiffViewMode.Inline, reopened.Store.Get<DiffSettings>().Mode);
        Assert.Equal(10, reopened.Store.Get<DiffSettings>().ContextLines);
        Assert.Equal(ChangesCommitMode.CommitAndPush, reopened.Store.Get<ChangesSettings>().CommitMode);
        var json = File.ReadAllText(reopened.FilePath);
        Assert.Contains("\"CommitAndPush\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecentRepository_MovesToTheTop_WithoutDuplicates_WithinTheCap()
    {
        var settings = new ShellSettings();
        var now = DateTimeOffset.UnixEpoch;

        for (var index = 0; index < ShellSettings.MaxRecentRepositories + 5; index++)
        {
            settings = settings.WithRecent($@"C:\repo{index}", now.AddMinutes(index));
        }

        settings = settings.WithRecent(@"C:\REPO10", now.AddDays(1));

        Assert.Equal(ShellSettings.MaxRecentRepositories, settings.RecentRepositories.Count);
        Assert.Equal(@"C:\REPO10", settings.RecentRepositories[0].Path);
        Assert.Single(settings.RecentRepositories, recent => string.Equals(recent.Path, @"C:\repo10", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnUnreadableFile_IsKeptAsideAndTheStoreStartsWithDefaults()
    {
        var path = Path.Combine(folder, "settings.json");
        File.WriteAllText(path, "{ this is not json");

        using var holder = new SettingsHolder(folder);

        Assert.Equal(ThemePreference.System, holder.Store.Get<ShellSettings>().Theme);
        Assert.True(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void AnUnreadableSection_ResetsOnlyThatSection()
    {
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{ \"ShellSettings\": { \"Theme\": \"Neon\" }, \"DiffSettings\": { \"ContextLines\": 25 } }");

        using var holder = new SettingsHolder(folder);

        Assert.Equal(ThemePreference.System, holder.Store.Get<ShellSettings>().Theme);
        Assert.Equal(25, holder.Store.Get<DiffSettings>().ContextLines);
    }

    [Fact]
    public void AnOlderFileWithTheRemovedSignCommitsValue_StillLoadsTheRestOfItsSection()
    {
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{ \"SettingsGit\": { \"SignCommits\": true, \"PruneOnFetch\": false, \"AutoFetchMinutes\": 15 } }");

        using var holder = new SettingsHolder(folder);

        Assert.False(holder.Store.Get<SettingsGit>().PruneOnFetch);
        Assert.Equal(15, holder.Store.Get<SettingsGit>().AutoFetchMinutes);
    }

    [Fact]
    public void ASaveThatFails_StaysPending_AndThrowsFromFlush()
    {
        using var holder = new SettingsHolder(folder);
        holder.Store.Update<ShellSettings>(current => current with { Theme = ThemePreference.Light });
        Directory.CreateDirectory(holder.FilePath);

        Assert.ThrowsAny<Exception>(() => holder.Store.Flush());

        Directory.Delete(holder.FilePath);
        holder.Store.Flush();
        Assert.True(File.Exists(holder.FilePath));
    }
}