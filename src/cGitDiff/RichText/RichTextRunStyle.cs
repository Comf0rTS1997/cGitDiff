namespace cGitDiff.RichText;

/// <summary>How one run of a bar text is drawn; the flags combine, so a run can be bold and in the code font.</summary>
[Flags]
public enum RichTextRunStyle
{
    Plain = 0,
    Bold = 1,
    Mono = 2,
}
