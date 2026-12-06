using System.Text;
using System.Text.Json;

namespace cGitDiff.Core.Rebase;

/// <summary>Keeps the messages typed for reworded commits by commit id in the rebase directory, so they survive a stop and are gone when git removes the directory.</summary>
public sealed class RebaseRewordStore
{
    public const string FileName = "cgitdiff-rewords.json";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly string directory;
    private Dictionary<string, string> messages = new(StringComparer.OrdinalIgnoreCase);
    private bool loaded;

    public RebaseRewordStore(string directory)
    {
        this.directory = directory;
    }

    private string FilePath => Path.Combine(directory, FileName);

    /// <summary>Remembers the messages and writes them down when the rebase directory exists; git owns that directory, so it is never created here.</summary>
    public void Save(IReadOnlyDictionary<string, string> newMessages)
    {
        messages = new Dictionary<string, string>(newMessages, StringComparer.OrdinalIgnoreCase);
        loaded = true;

        if (Directory.Exists(directory))
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(messages), Utf8);
        }
    }

    /// <summary>The message for a commit, matched on the shorter of the two ids as git abbreviates them in the todo list, or null when there is none.</summary>
    public string? Find(string commitId)
    {
        Load();

        if (commitId.Length == 0)
        {
            return null;
        }

        foreach (var (id, message) in messages)
        {
            if (id.StartsWith(commitId, StringComparison.OrdinalIgnoreCase) || commitId.StartsWith(id, StringComparison.OrdinalIgnoreCase))
            {
                return message;
            }
        }

        return null;
    }

    private void Load()
    {
        if (loaded)
        {
            return;
        }

        loaded = true;

        if (File.Exists(FilePath))
        {
            var read = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath, Utf8)) ?? [];
            messages = new Dictionary<string, string>(read, StringComparer.OrdinalIgnoreCase);
        }
    }
}
