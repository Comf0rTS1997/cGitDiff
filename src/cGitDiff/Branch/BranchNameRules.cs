namespace cGitDiff.Branch;

/// <summary>The rules of git check-ref-format for a short branch name, with plain-language answers.</summary>
public static class BranchNameRules
{
    private const string LockSuffix = ".lock";
    private const string ReflogMarker = "@{";
    private const string DoubleDot = "..";
    private const string DoubleSlash = "//";
    private const char Slash = '/';
    private const char Dot = '.';
    private const char Dash = '-';
    private const string AtSign = "@";

    private static readonly char[] ForbiddenCharacters = ['~', '^', ':', '?', '*', '[', '\\'];

    /// <summary>Returns why the name cannot be used, or null when it is a valid new branch name.</summary>
    public static string? Validate(string name, IReadOnlyCollection<string> existingNames)
    {
        var problem = FindFormatProblem(name);
        if (problem is not null)
        {
            return problem;
        }

        return existingNames.Contains(name, StringComparer.Ordinal) ? $"A branch named '{name}' already exists." : null;
    }

    private static string? FindFormatProblem(string name)
    {
        if (name.Length == 0)
        {
            return "Enter a branch name.";
        }

        if (name.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            return "A branch name cannot contain spaces or control characters.";
        }

        if (name.IndexOfAny(ForbiddenCharacters) >= 0)
        {
            return "A branch name cannot contain any of ~ ^ : ? * [ \\";
        }

        return FindShapeProblem(name);
    }

    private static string? FindShapeProblem(string name)
    {
        if (name == AtSign || name.Contains(ReflogMarker, StringComparison.Ordinal))
        {
            return "A branch name cannot be @ or contain @{.";
        }

        if (name.Contains(DoubleDot, StringComparison.Ordinal) || name.Contains(DoubleSlash, StringComparison.Ordinal))
        {
            return "A branch name cannot contain .. or //.";
        }

        if (name[0] == Dash || name[0] == Slash || name[^1] == Slash || name[^1] == Dot)
        {
            return "A branch name cannot start with - or /, or end with / or a dot.";
        }

        var components = name.Split(Slash);
        if (components.Any(part => part[0] == Dot || part.EndsWith(LockSuffix, StringComparison.Ordinal)))
        {
            return "No part of a branch name can start with a dot or end with .lock.";
        }

        return null;
    }
}
