using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using cGitDiff.Core.Conflict;
using Wpf.Ui.Controls;

namespace cGitDiff.Conflict;

/// <summary>The action bar above one chunk: Use ours or Use theirs with the line count in the side panes, the four choices or Reset in the result pane.</summary>
public sealed class ConflictChunkBar : Border
{
    private const string PaddingKey = "ConflictChunkBarPadding";
    private const string FontFamilyKey = "FontFamily";
    private const string FontSizeKey = "FontSizeCaption";
    private const string GapKey = "ThicknessRightSm";
    private const string ButtonStyleKey = "BtnSmallStyle";
    private const string AccentButtonStyleKey = "BtnSmallAccentStyle";
    private const string SubtleButtonStyleKey = "BtnSmallSubtleStyle";
    private const string DimStyleKey = "Dim3TextStyle";
    private const string UnresolvedTextKey = "WarnBrush";

    private readonly ConflictPaneKind kind;
    private ICommand? command;
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private (int Index, ConflictResolution Choice, int Lines)? shown;

    public ConflictChunkBar(ConflictPaneKind kind)
    {
        this.kind = kind;
        SetResourceReference(PaddingProperty, PaddingKey);
        SetResourceReference(TextElement.FontFamilyProperty, FontFamilyKey);
        SetResourceReference(TextElement.FontSizeProperty, FontSizeKey);
        Child = row;
    }

    /// <summary>Shows the state of one chunk; nothing is rebuilt while it is the same as the last call.</summary>
    public void Update(int chunkIndex, ConflictResolution choice, int lineCount, ICommand? chunkCommand)
    {
        if (shown == (chunkIndex, choice, lineCount) && ReferenceEquals(command, chunkCommand))
        {
            return;
        }

        command = chunkCommand;
        shown = (chunkIndex, choice, lineCount);
        row.Children.Clear();

        if (kind == ConflictPaneKind.Result)
        {
            BuildResultBar(chunkIndex, choice);
            return;
        }

        BuildSideBar(chunkIndex, choice, lineCount);
    }

    private static bool Chosen(ConflictPaneKind kind, ConflictResolution choice)
    {
        var side = kind == ConflictPaneKind.Ours ? ConflictResolution.Ours : ConflictResolution.Theirs;
        return choice == side || choice is ConflictResolution.OursThenTheirs or ConflictResolution.TheirsThenOurs;
    }

    private static string ChoiceText(ConflictResolution choice)
    {
        return choice switch
        {
            ConflictResolution.Ours => "ours",
            ConflictResolution.Theirs => "theirs",
            ConflictResolution.OursThenTheirs => "both",
            _ => "both (theirs first)",
        };
    }

    private void BuildSideBar(int index, ConflictResolution choice, int lineCount)
    {
        var side = kind == ConflictPaneKind.Ours ? ConflictResolution.Ours : ConflictResolution.Theirs;
        var chosen = Chosen(kind, choice);
        var button = Button($"Use {(kind == ConflictPaneKind.Ours ? "ours" : "theirs")}", index, side, chosen ? AccentButtonStyleKey : ButtonStyleKey);

        if (chosen)
        {
            button.Icon = new SymbolIcon { Symbol = SymbolRegular.Checkmark12 };
        }

        row.Children.Add(button);
        row.Children.Add(Text($"{lineCount} line{(lineCount == 1 ? string.Empty : "s")}", DimStyleKey, null));
    }

    private void BuildResultBar(int index, ConflictResolution choice)
    {
        if (choice != ConflictResolution.Unresolved)
        {
            row.Children.Add(Text($"Resolved with {ChoiceText(choice)}", DimStyleKey, null));
            var reset = Button("Reset", index, ConflictResolution.Unresolved, SubtleButtonStyleKey);
            reset.Icon = new SymbolIcon { Symbol = SymbolRegular.ArrowUndo16 };
            row.Children.Add(reset);
            return;
        }

        var unresolved = Text("Unresolved", null, UnresolvedTextKey);
        unresolved.FontWeight = FontWeights.Bold;
        row.Children.Add(unresolved);
        row.Children.Add(Button("Ours", index, ConflictResolution.Ours, ButtonStyleKey));
        row.Children.Add(Button("Theirs", index, ConflictResolution.Theirs, ButtonStyleKey));
        row.Children.Add(Button("Both", index, ConflictResolution.OursThenTheirs, ButtonStyleKey));
        row.Children.Add(Button("Both, theirs first", index, ConflictResolution.TheirsThenOurs, ButtonStyleKey));
    }

    private Wpf.Ui.Controls.Button Button(string text, int index, ConflictResolution resolution, string styleKey)
    {
        var button = new Wpf.Ui.Controls.Button
        {
            Content = text,
            Command = command,
            CommandParameter = new ConflictChunkChoice(index, resolution),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.SetResourceReference(StyleProperty, styleKey);
        button.SetResourceReference(MarginProperty, GapKey);
        return button;
    }

    private System.Windows.Controls.TextBlock Text(string text, string? styleKey, string? foregroundKey)
    {
        var block = new System.Windows.Controls.TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };

        if (styleKey is not null)
        {
            block.SetResourceReference(StyleProperty, styleKey);
        }

        if (foregroundKey is not null)
        {
            block.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, foregroundKey);
        }

        block.SetResourceReference(MarginProperty, GapKey);
        return block;
    }
}
