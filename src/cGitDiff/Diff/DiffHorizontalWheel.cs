using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace cGitDiff.Diff;

/// <summary>Turns Shift with the wheel, and the sideways wheel of a mouse or touchpad, into horizontal scrolling of the diff.</summary>
internal sealed class DiffHorizontalWheel
{
    private const int WmMouseHWheel = 0x020E;
    private const int WordBits = 16;
    private const double WheelNotch = 120;
    private const double CharactersPerNotch = 3;

    private readonly FrameworkElement owner;
    private readonly Func<IEnumerable<DiffTextPane>> panes;
    private HwndSource? source;

    public DiffHorizontalWheel(FrameworkElement owner, Func<IEnumerable<DiffTextPane>> panes)
    {
        this.owner = owner;
        this.panes = panes;
        owner.PreviewMouseWheel += OnPreviewMouseWheel;
        owner.Loaded += OnLoaded;
        owner.Unloaded += OnUnloaded;
    }

    /// <summary>Which modifier keys are down; tests replace it because they cannot press a key.</summary>
    public Func<ModifierKeys> Modifiers { get; set; } = () => Keyboard.Modifiers;

    /// <summary>Scrolls the wide side right by that many wheel notches, or left when negative; the other pane follows its shared place.</summary>
    public void Scroll(double notches)
    {
        DiffTextPane? wide = panes().OrderByDescending(pane => pane.MaxScrollLeft).FirstOrDefault();

        if (wide is null || wide.MaxScrollLeft <= 0)
        {
            return;
        }

        double step = notches * CharactersPerNotch * wide.TextArea.TextView.WideSpaceWidth;
        wide.ScrollLeftTo(Math.Clamp(wide.ScrollLeft + step, 0, wide.MaxScrollLeft));
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Modifiers() & ModifierKeys.Shift) == 0)
        {
            return;
        }

        Scroll(-e.Delta / WheelNotch);
        e.Handled = true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        source = PresentationSource.FromVisual(owner) as HwndSource;
        source?.AddHook(OnWindowMessage);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        source?.RemoveHook(OnWindowMessage);
        source = null;
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmMouseHWheel || !owner.IsMouseOver)
        {
            return IntPtr.Zero;
        }

        short delta = (short)(wParam.ToInt64() >> WordBits);
        Scroll(delta / WheelNotch);
        handled = true;
        return IntPtr.Zero;
    }
}
