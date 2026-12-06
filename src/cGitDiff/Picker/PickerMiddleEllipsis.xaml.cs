using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace cGitDiff.Picker;

/// <summary>Shows a name whose middle shrinks to an ellipsis, keeps the tail readable and highlights the filter match.</summary>
public partial class PickerMiddleEllipsis : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(PickerMiddleEllipsis),
        new PropertyMetadata(string.Empty, OnContentChanged));

    public static readonly DependencyProperty MatchStartProperty = DependencyProperty.Register(
        nameof(MatchStart),
        typeof(int),
        typeof(PickerMiddleEllipsis),
        new PropertyMetadata(PickerItem.NoMatch, OnContentChanged));

    public static readonly DependencyProperty MatchLengthProperty = DependencyProperty.Register(
        nameof(MatchLength),
        typeof(int),
        typeof(PickerMiddleEllipsis),
        new PropertyMetadata(0, OnContentChanged));

    private const string MatchBrushKey = "AccentTextBrush";

    public PickerMiddleEllipsis()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public int MatchStart
    {
        get => (int)GetValue(MatchStartProperty);
        set => SetValue(MatchStartProperty, value);
    }

    public int MatchLength
    {
        get => (int)GetValue(MatchLengthProperty);
        set => SetValue(MatchLengthProperty, value);
    }

    private static void OnContentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((PickerMiddleEllipsis)sender).Rebuild();
    }

    private static void Fill(TextBlock target, IEnumerable<PickerLabelSegment> segments)
    {
        target.Inlines.Clear();
        foreach (var segment in segments)
        {
            target.Inlines.Add(CreateRun(segment));
        }
    }

    private static Run CreateRun(PickerLabelSegment segment)
    {
        var run = new Run(segment.Text);
        if (segment.IsMatch)
        {
            run.FontWeight = FontWeights.Bold;
            run.SetResourceReference(TextElement.ForegroundProperty, MatchBrushKey);
        }

        return run;
    }

    private void Rebuild()
    {
        var parts = PickerLabelSplitter.Split(Text, MatchStart, MatchLength);
        Fill(HeadText, parts.Head);
        Fill(TailText, parts.Tail);
    }
}
