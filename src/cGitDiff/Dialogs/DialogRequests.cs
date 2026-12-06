using cGitDiff.Core.Git;

namespace cGitDiff.Dialogs;

/// <summary>A yes/no question; the confirm button is the default.</summary>
public sealed record ConfirmDialogRequest(string Title, string Message, string ConfirmText, string CancelText);

/// <summary>A destructive confirmation: the confirm button is danger-styled and focus starts on Cancel.</summary>
public sealed record DangerDialogRequest(string Title, string Consequence, string ConfirmText, string CancelText)
{
    /// <summary>Optional list shown under the text, for example the files that lose changes.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];
}

/// <summary>An error with an optional technical part, such as git's stderr, that the user can expand and copy.</summary>
public sealed record ErrorDialogRequest(string Title, string Message, string? Details)
{
    private const string CommandPrefix = "git ";

    /// <summary>Uses git's first meaningful stderr line as the message and the full stderr as the details.</summary>
    public static ErrorDialogRequest FromException(string title, Exception exception)
    {
        if (exception is not GitError git)
        {
            return new ErrorDialogRequest(title, exception.Message, null);
        }

        var details = $"{CommandPrefix}{string.Join(' ', git.Args)}{Environment.NewLine}exit code {git.ExitCode}{Environment.NewLine}{Environment.NewLine}{git.Stderr}";
        return new ErrorDialogRequest(title, git.Message, details);
    }
}

/// <summary>A one-line text question; Validate returns an error text, or null when the text is acceptable.</summary>
public sealed record PromptDialogRequest(string Title, string Label, string InitialText, string ConfirmText, Func<string, string?> Validate);

/// <summary>One option of a choice dialog, with an optional explanation under it.</summary>
public sealed record DialogChoice(string Label, string? Description);

/// <summary>A pick-one question shown as a radio list.</summary>
public sealed record ChoiceDialogRequest(string Title, string? Message, IReadOnlyList<DialogChoice> Choices, int InitialIndex, string ConfirmText);

/// <summary>A dialog around caller-supplied content, which is a view or a view model with a data template.</summary>
public sealed record CustomDialogRequest(string Title, object Content, string ConfirmText, string CancelText)
{
    /// <summary>The label of an extra footer button, such as Copy version info; empty for none.</summary>
    public string SecondaryText { get; init; } = string.Empty;

    /// <summary>What the extra button does.</summary>
    public Action? SecondaryAction { get; init; }

    /// <summary>True when the extra button also closes the dialog as confirmed; false keeps the dialog open.</summary>
    public bool SecondaryConfirms { get; init; }
}
