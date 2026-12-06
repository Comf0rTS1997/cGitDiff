using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Dialogs;

/// <summary>Content of the choice dialog: an optional message and a radio list with one pick.</summary>
public sealed class DialogChoiceViewModel : ObservableObject
{
    public DialogChoiceViewModel(string? message, IReadOnlyList<DialogChoice> choices, int initialIndex)
    {
        Message = message;
        Items = choices.Select((choice, index) => new DialogChoiceItem(choice, index == initialIndex)).ToList();
    }

    public string? Message { get; }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public IReadOnlyList<DialogChoiceItem> Items { get; }

    public int SelectedIndex
    {
        get
        {
            for (var index = 0; index < Items.Count; index++)
            {
                if (Items[index].IsSelected)
                {
                    return index;
                }
            }

            return -1;
        }
    }
}

/// <summary>One radio entry; the radio group clears the previous entry when another one is picked.</summary>
public sealed partial class DialogChoiceItem : ObservableObject
{
    [ObservableProperty]
    private bool isSelected;

    public DialogChoiceItem(DialogChoice choice, bool isSelected)
    {
        Label = choice.Label;
        Description = choice.Description;
        this.isSelected = isSelected;
    }

    public string Label { get; }

    public string? Description { get; }

    public bool HasDescription => !string.IsNullOrEmpty(Description);
}
