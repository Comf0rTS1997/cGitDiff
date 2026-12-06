namespace cGitDiff.Core.RepoSettings;

/// <summary>Parses "config -z --show-scope --get-regexp" output, where the last value of a key is the effective one.</summary>
internal static class RepoSettingsIdentityParser
{
    public const string NameKey = "user.name";
    public const string EmailKey = "user.email";
    public const string LocalScope = "local";

    private const char KeyValueSeparator = '\n';
    private const char FieldSeparator = '\0';
    private const int FieldsPerEntry = 2;
    private const int EntryOffset = 1;

    public static RepoSettingsIdentity Parse(string stdout)
    {
        string[] fields = stdout.Split(FieldSeparator, StringSplitOptions.RemoveEmptyEntries);
        var effective = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var local = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index + EntryOffset < fields.Length; index += FieldsPerEntry)
        {
            string scope = fields[index];
            string entry = fields[index + EntryOffset];
            int split = entry.IndexOf(KeyValueSeparator);
            string key = split < 0 ? entry : entry[..split];
            string value = split < 0 ? string.Empty : entry[(split + 1)..];

            effective[key] = value;

            if (string.Equals(scope, LocalScope, StringComparison.Ordinal))
            {
                local[key] = value;
            }
        }

        return new RepoSettingsIdentity(
            local.GetValueOrDefault(NameKey),
            local.GetValueOrDefault(EmailKey),
            effective.GetValueOrDefault(NameKey),
            effective.GetValueOrDefault(EmailKey));
    }
}
