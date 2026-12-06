using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>Places the hunk and collapsed-region controls over the visible rows of a pane; a small pool of controls is reused, never one per line.</summary>
public sealed class DiffRowActionLayer : Canvas
{
    private readonly TextView textView;
    private readonly List<DiffHunkRowView> hunkViews = [];
    private readonly List<DiffGapRowView> gapViews = [];
    private DiffDocumentModel? model;

    public DiffRowActionLayer(TextView textView)
    {
        this.textView = textView;
        textView.VisualLinesChanged += OnLayoutChanged;
        textView.ScrollOffsetChanged += OnLayoutChanged;
        SizeChanged += OnLayoutChanged;
    }

    public void SetModel(DiffDocumentModel? newModel)
    {
        model = newModel;
        Refresh();
    }

    public void Refresh()
    {
        int hunkUsed = 0;
        int gapUsed = 0;

        if (model is not null && textView.VisualLinesValid)
        {
            double offset = ShownOffset();

            foreach (VisualLine visual in textView.VisualLines)
            {
                int row = visual.FirstDocumentLine.LineNumber - 1;
                double top = visual.VisualTop - offset;

                if (!model.RowItems.TryGetValue(row, out object? item))
                {
                    continue;
                }

                if (item is DiffHunkRowItem hunk)
                {
                    Place(Take(hunkViews, hunkUsed++), hunk, top, visual.Height);
                }
                else if (item is DiffGapRowItem gap)
                {
                    Place(Take(gapViews, gapUsed++), gap, top, visual.Height);
                }
            }
        }

        Hide(hunkViews, hunkUsed);
        Hide(gapViews, gapUsed);
    }

    // The text view announces an offset before it cuts it back to its range, and asks for infinity on scroll to end; the lines are drawn at the cut value, so the controls are placed at that one.
    private double ShownOffset()
    {
        var scroll = (IScrollInfo)textView;
        double largest = Math.Max(0, scroll.ExtentHeight - scroll.ViewportHeight);
        return double.IsFinite(scroll.VerticalOffset) ? Math.Clamp(scroll.VerticalOffset, 0, largest) : largest;
    }

    private T Take<T>(List<T> pool, int index)
        where T : FrameworkElement, new()
    {
        if (index < pool.Count)
        {
            return pool[index];
        }

        var created = new T();
        pool.Add(created);
        Children.Add(created);
        return created;
    }

    private void Place(FrameworkElement view, object item, double top, double height)
    {
        if (!ReferenceEquals(view.DataContext, item))
        {
            view.DataContext = item;
        }

        view.Visibility = Visibility.Visible;
        view.Width = ActualWidth;
        view.Height = height;
        SetLeft(view, 0);
        SetTop(view, top);
    }

    private static void Hide<T>(List<T> pool, int used)
        where T : FrameworkElement
    {
        for (int i = used; i < pool.Count; i++)
        {
            pool[i].Visibility = Visibility.Collapsed;
        }
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        Refresh();
    }
}
