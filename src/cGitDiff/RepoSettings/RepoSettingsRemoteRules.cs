namespace cGitDiff.RepoSettings;

/// <summary>Plain-language checks of a remote name and URL before git sees them.</summary>
public static class RepoSettingsRemoteRules
{
    private const string LockSuffix = ".lock";
    private const string ReflogMarker = "@{";
    private const string DoubleDot = "..";
    private const char Dash = '-';
    private const char Slash = '/';
    private const char Dot = '.';

    private static readonly char[] ForbiddenCharacters = ['~', '^', ':', '?', '*', '[', '\\'];

    /// <summary>Returns why the name cannot be used, or null when it is a valid new remote name.</summary>
    public static string? ValidateName(string name, IReadOnlyCollection<string> existingNames)
    {
        var problem = FindNameProblem(name);

        if (problem is not null)
        {
            return problem;
        }

        return existingNames.Contains(name, StringComparer.Ordinal) ? $"A remote named '{name}' already exists." : null;
    }

    /// <summary>Returns why the URL or path cannot be used, or null when it can.</summary>
    public static string? ValidateUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "Enter the URL or folder of the remote.";
        }

        return url.TrimStart()[0] == Dash ? "A URL cannot start with -." : null;
    }

    private static string? FindNameProblem(string name)
    {
        if (name.Length == 0)
        {
            return "Enter a remote name.";
        }

        if (name.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)) || name.IndexOfAny(ForbiddenCharacters) >= 0)
        {
            return "A remote name cannot contain spaces, control characters or any of ~ ^ : ? * [ \\";
        }

        bool badShape = name[0] == Dash || name[0] == Slash || name[^1] == Slash || name[^1] == Dot
            || name.Contains(DoubleDot, StringComparison.Ordinal) || name.Contains(ReflogMarker, StringComparison.Ordinal)
            || name.EndsWith(LockSuffix, StringComparison.Ordinal);
        return badShape ? "A remote name cannot start with - or /, end with / or a dot, or contain .. or @{." : null;
    }
}
