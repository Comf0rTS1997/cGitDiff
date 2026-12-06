namespace cGitDiff.Core.History;

/// <summary>The pretty format shared by the log stream, the header read and the details read.</summary>
public static class HistoryLogFormat
{
    /// <summary>Separates the fields of one record; git drops newlines from names and the subject is one line, so no field holds it, and -z already uses NUL between records.</summary>
    public const byte FieldSeparator = 0x0A;

    public const string FieldSeparatorEscape = "%n";

    /// <summary>The unit separator an earlier format used; recorded output with it still parses.</summary>
    public const byte LegacyFieldSeparator = 0x1F;

    public const int HeaderFieldCount = 9;

    /// <summary>Id, parents, author name and email and time, committer name and email and time, subject.</summary>
    public const string HeaderFields = "%H%n%P%n%an%n%ae%n%at%n%cn%n%ce%n%ct%n%s";

    public const string FormatArgument = "--format=" + HeaderFields;
}
