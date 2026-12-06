using cGitDiff.Settings;

namespace cGitDiff.Tests.App;

/// <summary>A settings store on a file in a test folder.</summary>
public sealed class SettingsHolder : IDisposable
{
    public SettingsHolder(string folder)
    {
        FilePath = Path.Combine(folder, "settings.json");
        Store = new SettingsStore(new SettingsFile(FilePath));
    }

    public string FilePath { get; }

    public SettingsStore Store { get; }

    public void Dispose()
    {
        Store.Dispose();
    }
}