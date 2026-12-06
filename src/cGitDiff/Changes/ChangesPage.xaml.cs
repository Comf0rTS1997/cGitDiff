using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace cGitDiff.Changes;

/// <summary>The Changes page view: wires the list width and the diff focus; everything else is bound.</summary>
public partial class ChangesPage : UserControl
{
    private const string DefaultWidthKey = "ChangesListDefaultWidth";

    private ChangesViewModel? viewModel;

    public ChangesPage()
    {
        InitializeComponent();
        ListColumn.Width = new GridLength((double)FindResource(DefaultWidthKey));
        DataContextChanged += OnDataContextChanged;
        Splitter.DragCompleted += OnSplitterChanged;
        Splitter.KeyUp += OnSplitterKeyUp;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (viewModel is not null)
        {
            viewModel.DiffFocusRequested -= OnDiffFocusRequested;
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        viewModel = e.NewValue as ChangesViewModel;
        ApplyListWidth();

        if (viewModel is not null)
        {
            viewModel.DiffFocusRequested += OnDiffFocusRequested;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    // The navigator binds the view first and the view model loads its saved width when it activates, so the width must follow the property.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChangesViewModel.ListWidth))
        {
            ApplyListWidth();
        }
    }

    private void ApplyListWidth()
    {
        double width = viewModel is { ListWidth: > 0 } ? viewModel.ListWidth : (double)FindResource(DefaultWidthKey);
        ListColumn.Width = new GridLength(width);
    }

    private void OnDiffFocusRequested(object? sender, EventArgs e)
    {
        DiffPane.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void OnSplitterChanged(object sender, DragCompletedEventArgs e)
    {
        viewModel?.SaveListWidth(ListColumn.ActualWidth);
    }

    private void OnSplitterKeyUp(object sender, KeyEventArgs e)
    {
        viewModel?.SaveListWidth(ListColumn.ActualWidth);
    }
}
