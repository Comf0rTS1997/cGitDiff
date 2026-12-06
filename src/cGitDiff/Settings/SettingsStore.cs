using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace cGitDiff.Settings;

/// <summary>Keeps one record per type, saved as a named section of a single JSON file after a short quiet period.</summary>
public sealed class SettingsStore : ISettingsStore, IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly SettingsFile file;
    private readonly Lock writeGate = new();
    private readonly Lock gate = new();
    private readonly Dictionary<Type, object> records = [];
    private readonly Timer saveTimer;
    private readonly List<SettingsUnreadableNotice> notices = [];
    private JsonObject? root;
    private bool dirty;

    public SettingsStore(SettingsFile file)
    {
        this.file = file;
        saveTimer = new Timer(OnSaveTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Raised on a worker thread when a scheduled save failed; the change stays pending for the next save.</summary>
    public event EventHandler<Exception>? SaveFailed;

    /// <summary>Raised once for each part of the saved settings that could not be read, after the store let go of its lock; the app tells the user.</summary>
    public event EventHandler<SettingsUnreadableNotice>? Unreadable;

    public T Get<T>()
        where T : class, new()
    {
        T record;
        lock (gate)
        {
            record = GetLocked<T>();
        }

        RaiseNotices();
        return record;
    }

    public void Update<T>(Func<T, T> change)
        where T : class, new()
    {
        var changed = false;
        lock (gate)
        {
            var current = GetLocked<T>();
            var updated = change(current);
            if (!EqualityComparer<T>.Default.Equals(current, updated))
            {
                records[typeof(T)] = updated;
                Root[typeof(T).Name] = JsonSerializer.SerializeToNode(updated, SettingsJson.Options);
                dirty = true;
                saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
                changed = true;
            }
        }

        RaiseNotices();
        if (changed)
        {
            Changed?.Invoke(this, new SettingsChangedEventArgs(typeof(T)));
        }
    }

    public void Flush()
    {
        lock (writeGate)
        {
            string json;
            lock (gate)
            {
                if (!dirty)
                {
                    return;
                }

                dirty = false;
                json = Root.ToJsonString(SettingsJson.Options);
            }

            try
            {
                file.Write(json);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                lock (gate)
                {
                    dirty = true;
                }

                throw;
            }
        }
    }

    public void Dispose()
    {
        saveTimer.Dispose();
        Flush();
    }

    private JsonObject Root => root ??= ReadRoot();

    private JsonObject ReadRoot()
    {
        var read = file.Read();
        if (file.CorruptBackupPath is { } backup)
        {
            notices.Add(new SettingsUnreadableNotice(SettingsUnreadableNotice.WholeFile, [], backup));
        }

        return read;
    }

    private void RaiseNotices()
    {
        SettingsUnreadableNotice[] pending;
        lock (gate)
        {
            pending = [.. notices];
            notices.Clear();
        }

        foreach (var notice in pending)
        {
            Unreadable?.Invoke(this, notice);
        }
    }

    private T GetLocked<T>()
        where T : class, new()
    {
        if (records.TryGetValue(typeof(T), out var cached))
        {
            return (T)cached;
        }

        var loaded = Load<T>();
        records[typeof(T)] = loaded;
        return loaded;
    }

    private T Load<T>()
        where T : class, new()
    {
        var node = Root[typeof(T).Name];
        if (node is null)
        {
            return new T();
        }

        try
        {
            return node.Deserialize<T>(SettingsJson.Options) ?? new T();
        }
        catch (JsonException exception)
        {
            Trace.TraceWarning($"The settings section {typeof(T).Name} was partly unreadable: {exception.Message}");
            return SalvageSection<T>(node);
        }
    }

    // The valid values stay, the original text is kept aside, and the app is told once, so nothing is lost without a word.
    private T SalvageSection<T>(JsonNode node)
        where T : class, new()
    {
        var record = SettingsSalvage.Salvage<T>(node, out var unreadable);
        var backup = file.KeepAside(typeof(T).Name, node.ToJsonString(SettingsJson.Options));
        notices.Add(new SettingsUnreadableNotice(typeof(T).Name, unreadable, backup));
        return record;
    }

    private void OnSaveTimer(object? state)
    {
        try
        {
            Flush();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"Saving the settings failed: {exception.Message}");
            SaveFailed?.Invoke(this, exception);
        }
    }
}
