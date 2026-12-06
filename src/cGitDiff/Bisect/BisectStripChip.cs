using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;
using Wpf.Ui.Controls;

namespace cGitDiff.Bisect;

/// <summary>One clickable commit in the status strip; clicking shows the commit in History.</summary>
public sealed class BisectStripChip
{
    public BisectStripChip(BisectChipKind kind, GitObjectId id, string shortId, string toolTip, Func<GitObjectId, Task> show)
    {
        Kind = kind;
        ShortId = shortId;
        ToolTip = toolTip;
        ShowCommand = new AsyncRelayCommand(() => show(id));
    }

    public BisectChipKind Kind { get; }

    public string ShortId { get; }

    public string ToolTip { get; }

    public ICommand ShowCommand { get; }

    /// <summary>The Fluent glyph, which the commit under test does not use: it draws the demo's bisect path icon.</summary>
    public SymbolRegular Icon => Kind switch
    {
        BisectChipKind.Good => SymbolRegular.Checkmark24,
        BisectChipKind.Test => default,
        _ => SymbolRegular.Dismiss24,
    };

    public bool UsesBisectGlyph => Kind == BisectChipKind.Test;
}
