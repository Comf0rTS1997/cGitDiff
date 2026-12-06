using System.Text;

namespace cGitDiff.Core.Rebase;

/// <summary>Reads and writes the git-rebase-todo format.</summary>
public sealed class RebaseTodoService : IRebaseTodoService
{
    public const string FirstCannotSquashMessage = "The first commit cannot be squash or fixup, because there is no commit before it to join.";
    public const string EmptyMessageMessage = "A reworded commit needs a message.";

    private const char OptionPrefix = '-';
    private const char Separator = ' ';
    private const string SubjectMarker = "# ";
    private const string LineEnding = "\n";

    private static readonly Dictionary<string, RebaseTodoAction> Commands = new(StringComparer.Ordinal)
    {
        ["pick"] = RebaseTodoAction.Pick,
        ["p"] = RebaseTodoAction.Pick,
        ["reword"] = RebaseTodoAction.Reword,
        ["r"] = RebaseTodoAction.Reword,
        ["edit"] = RebaseTodoAction.Edit,
        ["e"] = RebaseTodoAction.Edit,
        ["squash"] = RebaseTodoAction.Squash,
        ["s"] = RebaseTodoAction.Squash,
        ["fixup"] = RebaseTodoAction.Fixup,
        ["f"] = RebaseTodoAction.Fixup,
        ["drop"] = RebaseTodoAction.Drop,
        ["d"] = RebaseTodoAction.Drop,
    };

    public IReadOnlyList<RebaseTodoLine> Parse(string todoText)
    {
        return Parse(todoText, RebaseCommentSyntax.DefaultPrefix);
    }

    public IReadOnlyList<RebaseTodoLine> Parse(string todoText, string commentPrefix)
    {
        var lines = new List<RebaseTodoLine>();

        foreach (var raw in todoText.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();

            if (line.Length == 0 || line.StartsWith(commentPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            lines.Add(ParseLine(line, commentPrefix));
        }

        return lines;
    }

    public string Serialize(IReadOnlyList<RebaseTodoLine> lines)
    {
        var builder = new StringBuilder();

        foreach (var line in lines)
        {
            builder.Append(line is RebaseTodoCommit commit ? Format(commit) : ((RebaseTodoPassthrough)line).Text);
            builder.Append(LineEnding);
        }

        return builder.ToString();
    }

    public string? Validate(IReadOnlyList<RebaseTodoLine> lines)
    {
        var commits = lines.OfType<RebaseTodoCommit>().ToList();
        var firstKept = commits.FirstOrDefault(commit => commit.Action != RebaseTodoAction.Drop);

        if (firstKept is not null && firstKept.Action is RebaseTodoAction.Squash or RebaseTodoAction.Fixup)
        {
            return FirstCannotSquashMessage;
        }

        return commits.Any(commit => commit.Action == RebaseTodoAction.Reword && commit.NewMessage is not null && string.IsNullOrWhiteSpace(commit.NewMessage))
            ? EmptyMessageMessage
            : null;
    }

    private static RebaseTodoLine ParseLine(string line, string commentPrefix)
    {
        var parts = line.Split(Separator, 2);

        if (!Commands.TryGetValue(parts[0], out var action) || parts.Length < 2)
        {
            return new RebaseTodoPassthrough(line);
        }

        var rest = parts[1].TrimStart();
        string? option = null;

        if (rest.Length > 0 && rest[0] == OptionPrefix)
        {
            var split = rest.Split(Separator, 2);
            option = split[0];
            rest = split.Length > 1 ? split[1].TrimStart() : string.Empty;
        }

        var idAndSubject = rest.Split(Separator, 2);
        var subject = idAndSubject.Length > 1 ? SubjectOf(idAndSubject[1], commentPrefix) : string.Empty;
        return new RebaseTodoCommit(action, idAndSubject[0], subject) { Option = option };
    }

    /// <summary>Takes off the one marker git writes before the subject, which is the hash sign whatever the comment character is, so a subject that starts with a hash sign keeps it.</summary>
    private static string SubjectOf(string text, string commentPrefix)
    {
        var trimmed = text.Trim();

        if (trimmed.StartsWith(commentPrefix, StringComparison.Ordinal))
        {
            return trimmed[commentPrefix.Length..].TrimStart();
        }

        return trimmed.StartsWith(RebaseCommentSyntax.DefaultPrefix, StringComparison.Ordinal) ? trimmed[RebaseCommentSyntax.DefaultPrefix.Length..].TrimStart() : trimmed;
    }

    private static string Format(RebaseTodoCommit commit)
    {
        var command = commit.Action.ToString().ToLowerInvariant();
        var option = commit.Option is null || commit.Action != RebaseTodoAction.Fixup ? string.Empty : Separator + commit.Option;
        var subject = commit.Subject.Length == 0 ? string.Empty : Separator + SubjectMarker + commit.Subject;
        return command + option + Separator + commit.CommitId + subject;
    }
}
