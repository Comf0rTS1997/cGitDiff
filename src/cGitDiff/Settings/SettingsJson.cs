using System.Text.Json;
using System.Text.Json.Serialization;

namespace cGitDiff.Settings;

/// <summary>The one set of JSON options for settings records and view state, so enums read as names everywhere.</summary>
public static class SettingsJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
