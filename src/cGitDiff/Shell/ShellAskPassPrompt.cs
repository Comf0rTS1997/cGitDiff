namespace cGitDiff.Shell;

/// <summary>Decides from git's or ssh's prompt text whether the answer must be hidden while it is typed.</summary>
public static class ShellAskPassPrompt
{
    private static readonly string[] SecretWords = ["password", "passphrase", "pin", "passcode", "token", "secret"];

    private static readonly char[] WordSeparators = [' ', '\'', '"', ':', '@', '/', '\\', '(', ')', '[', ']', ',', '.', '?'];

    /// <summary>True for passwords and passphrases; false only for a prompt that starts with "Username" or asks ssh's host key question.</summary>
    public static bool IsSecret(string prompt)
    {
        if (AsksForSecret(prompt))
        {
            return true;
        }

        return !(StartsWithUsername(prompt) || AsksHostKeyQuestion(prompt));
    }

    // Whole words only, so a host or user named "login" never matters while "Enter passphrase for key" always hides.
    private static bool AsksForSecret(string prompt)
    {
        var words = prompt.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries);
        return words.Any(word => SecretWords.Contains(word, StringComparer.OrdinalIgnoreCase));
    }

    private static bool StartsWithUsername(string prompt)
    {
        return prompt.TrimStart().StartsWith("Username", StringComparison.OrdinalIgnoreCase);
    }

    private static bool AsksHostKeyQuestion(string prompt)
    {
        return prompt.Contains("(yes/no", StringComparison.OrdinalIgnoreCase);
    }
}
