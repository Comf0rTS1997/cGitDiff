namespace cGitDiff.Picker;

/// <summary>Keeps one picker open at a time per window: opening a picker closes the one that was open.</summary>
public sealed class PickerCoordinator
{
    private PickerViewModel? open;

    public void Opened(PickerViewModel picker)
    {
        if (open is not null && !ReferenceEquals(open, picker))
        {
            open.Close();
        }

        open = picker;
    }

    public void Closed(PickerViewModel picker)
    {
        if (ReferenceEquals(open, picker))
        {
            open = null;
        }
    }
}
