using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Picker;

/// <summary>One pivot header of a picker, such as Locals or Remotes.</summary>
public sealed partial class PickerTab : ObservableObject
{
    [ObservableProperty]
    private bool isSelected;

    public PickerTab(string key, string title)
    {
        Key = key;
        Title = title;
    }

    public string Key { get; }

    public string Title { get; }
}
