using System.Diagnostics;
using System.Text.Json;
using cGitDiff.Settings;

namespace cGitDiff.Workspace;

/// <summary>Keeps typed state records per worktree and writes them through the settings store.</summary>
public sealed class WorkspaceViewState : IWorkspaceViewState
{
    private readonly ISettingsStore settings;
    private readonly Lock gate = new();
    private readonly Dictionary<(string Key, Type Type), object> cache = [];

    public WorkspaceViewState(ISettingsStore settings)
    {
        this.settings = settings;
    }

    public T Get<T>(string worktreeKey)
        where T : class, new()
    {
        lock (gate)
        {
            return GetLocked<T>(worktreeKey);
        }
    }

    public void Update<T>(string worktreeKey, Func<T, T> change)
        where T : class, new()
    {
        lock (gate)
        {
            var current = GetLocked<T>(worktreeKey);
            var updated = change(current);
            if (EqualityComparer<T>.Default.Equals(current, updated))
            {
                return;
            }

            cache[(worktreeKey, typeof(T))] = updated;
            var element = JsonSerializer.SerializeToElement(updated, SettingsJson.Options);
            settings.Update<WorkspaceViewStateRecord>(record => record with { Worktrees = WithBag(record.Worktrees, worktreeKey, typeof(T).Name, element) });
        }
    }

    private static Dictionary<string, IReadOnlyDictionary<string, JsonElement>> WithBag(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, JsonElement>> worktrees,
        string worktreeKey,
        string bagName,
        JsonElement element)
    {
        var bags = worktrees.TryGetValue(worktreeKey, out var existing)
            ? new Dictionary<string, JsonElement>(existing)
            : new Dictionary<string, JsonElement>();
        bags[bagName] = element;

        var copy = new Dictionary<string, IReadOnlyDictionary<string, JsonElement>>(worktrees);
        copy[worktreeKey] = bags;
        return copy;
    }

    private T GetLocked<T>(string worktreeKey)
        where T : class, new()
    {
        if (cache.TryGetValue((worktreeKey, typeof(T)), out var cached))
        {
            return (T)cached;
        }

        var loaded = Load<T>(worktreeKey);
        cache[(worktreeKey, typeof(T))] = loaded;
        return loaded;
    }

    private T Load<T>(string worktreeKey)
        where T : class, new()
    {
        var worktrees = settings.Get<WorkspaceViewStateRecord>().Worktrees;
        if (!worktrees.TryGetValue(worktreeKey, out var bags) || !bags.TryGetValue(typeof(T).Name, out var element))
        {
            return new T();
        }

        try
        {
            return element.Deserialize<T>(SettingsJson.Options) ?? new T();
        }
        catch (JsonException exception)
        {
            Trace.TraceWarning($"The saved view state {typeof(T).Name} of {worktreeKey} was unreadable and reset: {exception.Message}");
            return new T();
        }
    }
}
