namespace cGitDiff.Settings;

/// <summary>Per-feature settings records kept in one JSON file; each feature reads and writes only its own record type.</summary>
public interface ISettingsStore
{
    /// <summary>Raised after a record changed, on the thread that changed it.</summary>
    event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>The record of type T, or a new default one when nothing was saved yet.</summary>
    T Get<T>()
        where T : class, new();

    /// <summary>Replaces the record of type T with the result of the change and schedules a save.</summary>
    void Update<T>(Func<T, T> change)
        where T : class, new();

    /// <summary>Writes pending changes now; the app calls it on exit.</summary>
    void Flush();
}
