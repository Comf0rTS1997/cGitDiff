using System.Text.Json;

namespace cGitDiff.Core.Rebase;

/// <summary>What the editor process of git sends to the waiting app: the file it was asked to edit.</summary>
public sealed record RebaseEditorRequest(string Kind, string Path, string Content);

/// <summary>The app's answer; when Accepted is false the user cancelled and the editor must fail so git stops.</summary>
public sealed record RebaseEditorResponse(bool Accepted, string Content);

/// <summary>The names and the wire format shared by the editor process and the waiting app: one JSON line each way over a named pipe.</summary>
public static class RebaseEditorProtocol
{
    public const string PipeVariable = "CGITDIFF_EDITOR_PIPE";
    public const string TodoKind = "todo";
    public const string MessageKind = "message";
    public const string PipePrefix = "cgitdiff-editor-";
    public const int ConnectTimeoutMilliseconds = 5000;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, Options);
    }

    public static T Deserialize<T>(string line)
    {
        return JsonSerializer.Deserialize<T>(line, Options) ?? throw new InvalidDataException("The editor message is empty.");
    }
}
