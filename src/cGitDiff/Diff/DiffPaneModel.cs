using ICSharpCode.AvalonEdit.Document;

namespace cGitDiff.Diff;

/// <summary>The lines of one text pane: one text and one row description per document line.</summary>
public sealed class DiffPaneModel
{
    private const char LineSeparator = '\n';

    private string? text;
    private int? maxLineNumber;
    private TextDocument? prepared;

    public DiffPaneModel(string[] texts, DiffRow[] rows)
    {
        Texts = texts;
        Rows = rows;
        PairPane = this;
    }

    public string[] Texts { get; }

    public DiffRow[] Rows { get; }

    /// <summary>The pane that holds the word-diff partners of this pane's rows: the other pane in split mode, this one inline.</summary>
    public DiffPaneModel PairPane { get; internal set; }

    /// <summary>The document text; the line count of the document equals the row count.</summary>
    public string Text => text ??= string.Join(LineSeparator, Texts);

    public int MaxLineNumber => maxLineNumber ??= ComputeMaxLineNumber();

    /// <summary>Makes the editor document now, so a thread other than the UI thread can do that work for a long file; TakeDocument hands it to the editor.</summary>
    public void PrepareDocument()
    {
        _ = MaxLineNumber;
        var document = new TextDocument(Text);
        document.SetOwnerThread(null);
        prepared = document;
    }

    /// <summary>The editor document of this pane, ready made when PrepareDocument ran, owned by the calling thread.</summary>
    public TextDocument TakeDocument()
    {
        TextDocument document = prepared ?? new TextDocument(Text);
        prepared = null;
        document.SetOwnerThread(Thread.CurrentThread);
        return document;
    }

    private int ComputeMaxLineNumber()
    {
        int max = 0;

        foreach (DiffRow row in Rows)
        {
            max = Math.Max(max, Math.Max(row.OldLineNumber, row.NewLineNumber));
        }

        return max;
    }
}
