using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace cGitDiff.Settings;

/// <summary>Reads and atomically replaces the settings JSON file.</summary>
public sealed class SettingsFile
{
    private const string TempSuffix = ".tmp";
    private const string CorruptSuffix = ".corrupt";
    private const string UnreadableSuffix = ".unreadable";

    private readonly string path;

    public SettingsFile(string path)
    {
        this.path = path;
    }

    /// <summary>Where the last unreadable file was moved to, or null when none was.</summary>
    public string? CorruptBackupPath { get; private set; }

    /// <summary>Writes the raw text of an unreadable section next to the file and returns where; null when that failed too.</summary>
    public string? KeepAside(string section, string json)
    {
        var backup = $"{path}.{section}{UnreadableSuffix}";
        try
        {
            File.WriteAllText(backup, json);
            return backup;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"The unreadable settings section {section} could not be kept aside in {backup}: {exception.Message}");
            return null;
        }
    }

    /// <summary>The saved sections; an unreadable file is kept aside as a backup and the app starts with defaults.</summary>
    public JsonObject Read()
    {
        if (!File.Exists(path))
        {
            return new JsonObject();
        }

        try
        {
            var text = File.ReadAllText(path);
            return JsonNode.Parse(text) as JsonObject ?? throw new JsonException("The settings root is not an object.");
        }
        catch (JsonException exception)
        {
            var backup = path + CorruptSuffix;
            File.Move(path, backup, true);
            CorruptBackupPath = backup;
            Trace.TraceError($"The settings file {path} was unreadable and moved to {backup}: {exception.Message}");
            return new JsonObject();
        }
    }

    public void Write(string json)
    {
        var directory = Path.GetDirectoryName(path) ?? throw new InvalidOperationException($"The settings path {path} has no folder.");
        Directory.CreateDirectory(directory);
        var temp = path + TempSuffix;
        File.WriteAllText(temp, json);
        if (File.Exists(path))
        {
            File.Replace(temp, path, null);
            return;
        }

        File.Move(temp, path);
    }
}
