using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace cGitDiff.Settings;

/// <summary>Tells that part of the saved settings could not be read: which, what was kept of it and where the original went.</summary>
public sealed record SettingsUnreadableNotice(string Section, IReadOnlyList<string> Properties, string? BackupPath)
{
    public const string WholeFile = "settings.json";

    /// <summary>The plain words the app shows the user once.</summary>
    public string Describe()
    {
        var kept = BackupPath is null ? "The original could not be saved aside." : $"The original was kept in {BackupPath}.";
        if (Section == WholeFile)
        {
            return $"The settings file could not be read, so cGitDiff started with the defaults. {kept}";
        }

        var which = Properties.Count > 0 ? $"{string.Join(", ", Properties)} in {Section}" : Section;
        return $"These settings could not be read and were reset to their defaults: {which}. Everything else was kept. {kept}";
    }
}

/// <summary>Reads a settings section one property at a time, so one bad value costs only that value.</summary>
public static class SettingsSalvage
{
    /// <summary>A new record holding every property that reads, and the names of those that did not; a section that is not an object loses all of it.</summary>
    public static T Salvage<T>(JsonNode? section, out IReadOnlyList<string> unreadable)
        where T : class, new()
    {
        var record = new T();
        var failed = new List<string>();
        unreadable = failed;
        if (section is not JsonObject values)
        {
            return record;
        }

        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(candidate => candidate.SetMethod is { IsPublic: true }))
        {
            if (values[property.Name] is not { } value)
            {
                continue;
            }

            try
            {
                property.SetValue(record, value.Deserialize(property.PropertyType, SettingsJson.Options));
            }
            catch (JsonException exception)
            {
                failed.Add(property.Name);
                Trace.TraceWarning($"The setting {typeof(T).Name}.{property.Name} was unreadable and reset to its default: {exception.Message}");
            }
        }

        return record;
    }
}
