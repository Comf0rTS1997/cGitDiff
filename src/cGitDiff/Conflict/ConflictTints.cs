using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.Conflict;

namespace cGitDiff.Conflict;

/// <summary>The fill of a conflict chunk in each pane, from the demo tokens: ours accent-soft, theirs purple, unresolved warn-soft, resolved add-line.</summary>
public static class ConflictTints
{
    public const string OursKey = "AccentSoftBrush";
    public const string TheirsKey = "TheirsBrush";
    public const string BaseKey = "SelBrush";
    public const string UnresolvedKey = "WarnSoftBrush";
    public const string UnresolvedTextKey = "WarnBrush";
    public const string ResolvedKey = "AddLineBrush";
    public const string CurrentBarKey = "AccentBrush";

    public static Brush? FillFor(FrameworkElement owner, ConflictPaneKind kind, ConflictResolution choice)
    {
        return owner.TryFindResource(KeyFor(kind, choice)) as Brush;
    }

    public static bool IsUnresolved(ConflictPaneKind kind, ConflictResolution choice)
    {
        return kind == ConflictPaneKind.Result && choice == ConflictResolution.Unresolved;
    }

    private static string KeyFor(ConflictPaneKind kind, ConflictResolution choice)
    {
        return kind switch
        {
            ConflictPaneKind.Ours => OursKey,
            ConflictPaneKind.Theirs => TheirsKey,
            ConflictPaneKind.Base => BaseKey,
            _ => choice == ConflictResolution.Unresolved ? UnresolvedKey : ResolvedKey,
        };
    }
}
