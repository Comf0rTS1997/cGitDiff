using cGitDiff.Core.Conflict;

namespace cGitDiff.Conflict;

/// <summary>The choice made for each chunk of one file plus the hand edits of the result, which together decide the text that is saved.</summary>
public sealed class ConflictResolutionModel
{
    private readonly ConflictResolution[] choices;
    private ConflictPane generated;
    private string? editedText;

    public ConflictResolutionModel(ConflictDocument document)
    {
        Document = document;
        choices = new ConflictResolution[document.ChunkCount];
        generated = document.BuildResult(choices);
    }

    public ConflictDocument Document { get; }

    public int ChunkCount => Document.ChunkCount;

    /// <summary>True once the user typed in the result, after which the chunk buttons no longer apply.</summary>
    public bool IsEdited => editedText is not null;

    public IReadOnlyList<ConflictResolution> Choices => choices;

    public string ResultText => editedText ?? generated.Text;

    /// <summary>Where the chunks sit in the result; empty once the result was edited, because the lines have moved.</summary>
    public ConflictPane ResultPane => editedText is null ? generated : new ConflictPane(editedText, []);

    public int ResolvedCount => choices.Count(choice => choice != ConflictResolution.Unresolved);

    /// <summary>True while the result still holds conflict markers; saving is refused then.</summary>
    public bool HasMarkers => ConflictMarkerParser.ContainsMarkers(ResultText);

    /// <summary>Applies a choice to one chunk; false when the result was edited by hand, because the chunk can no longer be found in it.</summary>
    public bool Pick(int chunkIndex, ConflictResolution resolution)
    {
        if (chunkIndex < 0 || chunkIndex >= choices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkIndex), chunkIndex, "There is no such conflict chunk.");
        }

        if (IsEdited)
        {
            return false;
        }

        choices[chunkIndex] = resolution;
        generated = Document.BuildResult(choices);
        return true;
    }

    /// <summary>Applies one choice to every chunk and drops the hand edits.</summary>
    public void PickAll(ConflictResolution resolution)
    {
        Array.Fill(choices, resolution);
        editedText = null;
        generated = Document.BuildResult(choices);
    }

    /// <summary>Records what the user typed; text equal to the generated result is not an edit.</summary>
    public void SetEditedText(string text)
    {
        editedText = string.Equals(text, generated.Text, StringComparison.Ordinal) ? null : text;
    }

    /// <summary>Drops the hand edits and goes back to the text the chunk choices give.</summary>
    public void DiscardEdits()
    {
        editedText = null;
    }
}
