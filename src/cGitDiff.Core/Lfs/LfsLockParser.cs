using System.Globalization;
using System.Text.Json;

namespace cGitDiff.Core.Lfs;

/// <summary>Parses the JSON that "git lfs locks --json" prints, with and without --verify.</summary>
internal static class LfsLockParser
{
    private const string OursProperty = "ours";
    private const string TheirsProperty = "theirs";
    private const string IdProperty = "id";
    private const string PathProperty = "path";
    private const string OwnerProperty = "owner";
    private const string NameProperty = "name";
    private const string LockedAtProperty = "locked_at";

    /// <summary>Reads {"ours":[...],"theirs":[...]}; the server decides which locks are the user's.</summary>
    public static IReadOnlyList<LfsLock> ParseVerified(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var locks = new List<LfsLock>();
        AddAll(locks, document.RootElement, OursProperty, true);
        AddAll(locks, document.RootElement, TheirsProperty, false);
        return locks;
    }

    /// <summary>Reads a plain array; a lock is the user's when its owner name equals currentUser.</summary>
    public static IReadOnlyList<LfsLock> ParsePlain(string json, string? currentUser)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var locks = new List<LfsLock>();

        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return locks;
        }

        foreach (JsonElement element in document.RootElement.EnumerateArray())
        {
            LfsLock? parsed = ParseLock(element, false);

            if (parsed is not null)
            {
                bool isMine = currentUser is not null && string.Equals(parsed.Owner, currentUser, StringComparison.OrdinalIgnoreCase);
                locks.Add(parsed with { IsMine = isMine });
            }
        }

        return locks;
    }

    private static void AddAll(List<LfsLock> target, JsonElement root, string property, bool isMine)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(property, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement element in list.EnumerateArray())
        {
            LfsLock? parsed = ParseLock(element, isMine);

            if (parsed is not null)
            {
                target.Add(parsed);
            }
        }
    }

    private static LfsLock? ParseLock(JsonElement element, bool isMine)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(PathProperty, out JsonElement path) || path.GetString() is not { Length: > 0 } pathText)
        {
            return null;
        }

        string id = element.TryGetProperty(IdProperty, out JsonElement idElement) ? idElement.ToString() : string.Empty;
        return new LfsLock(id, pathText, OwnerOf(element), isMine, LockedAtOf(element));
    }

    private static string OwnerOf(JsonElement element)
    {
        bool hasOwner = element.TryGetProperty(OwnerProperty, out JsonElement owner) && owner.ValueKind == JsonValueKind.Object;
        return hasOwner && owner.TryGetProperty(NameProperty, out JsonElement name) ? name.GetString() ?? string.Empty : string.Empty;
    }

    private static DateTimeOffset? LockedAtOf(JsonElement element)
    {
        bool hasText = element.TryGetProperty(LockedAtProperty, out JsonElement lockedAt) && lockedAt.ValueKind == JsonValueKind.String;
        return hasText && DateTimeOffset.TryParse(lockedAt.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset when) ? when : null;
    }
}
