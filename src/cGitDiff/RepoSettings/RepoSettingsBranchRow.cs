using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.RepoSettings;

/// <summary>One local branch with the upstream drop-down; choosing a value runs the change at once.</summary>
public sealed partial class RepoSettingsBranchRow : ObservableObject
{
    public const string NoUpstreamChoice = "(none — not tracking)";

    private const string GoneSuffix = " (gone)";

    private readonly ICommand applyCommand;

    [ObservableProperty]
    private string selectedUpstream;

    public RepoSettingsBranchRow(string name, bool isCurrent, string? upstream, bool isGone, int ahead, int behind, IReadOnlyList<string> remoteChoices, ICommand applyCommand)
    {
        Name = name;
        IsCurrent = isCurrent;
        IsGone = isGone;
        Ahead = ahead;
        Behind = behind;
        this.applyCommand = applyCommand;

        var goneChoice = isGone && upstream is not null ? upstream + GoneSuffix : null;
        Choices = goneChoice is null ? remoteChoices : [.. remoteChoices, goneChoice];
        selectedUpstream = goneChoice ?? upstream ?? NoUpstreamChoice;
    }

    public string Name { get; }

    public bool IsCurrent { get; }

    public bool IsGone { get; }

    public int Ahead { get; }

    public int Behind { get; }

    /// <summary>The drop-down entries: (none), every remote branch, and the vanished upstream while there is one.</summary>
    public IReadOnlyList<string> Choices { get; }

    public string StatusText => IsGone ? "gone" : Ahead + Behind == 0 ? string.Empty : $"↑{Ahead} ↓{Behind}";

    /// <summary>The upstream to set, or null for (none).</summary>
    public string? UpstreamValue => SelectedUpstream == NoUpstreamChoice ? null : SelectedUpstream;

    public bool IsGoneChoice(string choice)
    {
        return IsGone && choice.EndsWith(GoneSuffix, StringComparison.Ordinal);
    }

    partial void OnSelectedUpstreamChanged(string value)
    {
        if (!IsGoneChoice(value) && applyCommand.CanExecute(this))
        {
            applyCommand.Execute(this);
        }
    }
}
