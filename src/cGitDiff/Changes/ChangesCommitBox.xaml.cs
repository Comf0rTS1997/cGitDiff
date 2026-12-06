using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using cGitDiff.Menus;

namespace cGitDiff.Changes;

/// <summary>The commit box view; the arrow button opens the menu that picks what the main button does.</summary>
public partial class ChangesCommitBox : UserControl
{
    private ChangesCommitViewModel? viewModel;

    public ChangesCommitBox()
    {
        InitializeComponent();
        ModeButton.Click += OnModeButtonClick;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (viewModel is not null)
        {
            viewModel.SummaryFocusRequested -= OnSummaryFocusRequested;
        }

        viewModel = e.NewValue as ChangesCommitViewModel;

        if (viewModel is not null)
        {
            viewModel.SummaryFocusRequested += OnSummaryFocusRequested;
        }
    }

    private void OnSummaryFocusRequested(object? sender, EventArgs e)
    {
        SummaryBox.Focus();
    }

    private void OnModeButtonClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ChangesCommitViewModel commit)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(commit.BuildMenu());
        menu.PlacementTarget = ModeButton;
        menu.Placement = PlacementMode.Top;
        menu.IsOpen = true;
    }
}
