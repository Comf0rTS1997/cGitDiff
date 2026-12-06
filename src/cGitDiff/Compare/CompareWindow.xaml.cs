using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.FileTree;
using cGitDiff.Menus;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Compare;

/// <summary>One comparison in a window of its own; it only hosts the dialogs and toasts and forwards the editing of the two refs, everything else binds.</summary>
public partial class CompareWindow : FluentWindow
{
    private readonly CompareViewModel model;

    public CompareWindow(CompareViewModel model, IDialogService dialogs, IToastService toasts, IWorkspaceNavigator navigator, WindowingPageAccess pages)
    {
        this.model = model;
        pages.Restrict(navigator, toasts);
        model.SpecChanged += (_, spec) => SpecChanged?.Invoke(this, spec);
        DataContext = model;
        InitializeComponent();
        dialogs.AttachHost(DialogHost);
        toasts.AttachHost(SnackbarHost);
    }

    /// <summary>Raised when the user chose other refs in the window.</summary>
    public event EventHandler<CompareSpec>? SpecChanged;

    /// <summary>Starts the comparison; the window opens at once and the lists fill in as git answers.</summary>
    public void Start(RepoContext repo, CompareSpec spec)
    {
        _ = model.StartAsync(repo, spec);

        if (model.NeedsSecondRef)
        {
            Loaded += (_, _) => ToBox.Focus();
        }
    }

    private void OnRefDropDownClosed(object? sender, EventArgs e)
    {
        model.ApplyRefsCommand.Execute(null);
    }

    private void OnRefKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            model.ApplyRefsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnFileRightClick(object sender, MouseButtonEventArgs e)
    {
        if (FileItemOf(e.OriginalSource) is { } item && item.DataContext is not FileTreeFolderRow)
        {
            item.IsSelected = true;
        }
    }

    // A folder row has no file menu, so a right click on it must not open the menu of the file selected elsewhere.
    private void OnFileContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;

        if (RowsList.SelectedItem is not CompareFileRow row || FileItemOf(e.OriginalSource)?.DataContext is FileTreeFolderRow)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(model.BuildFileMenu(row));

        if (menu.Items.Count == 0)
        {
            return;
        }

        menu.PlacementTarget = RowsList;
        menu.IsOpen = true;
    }

    private static ListBoxItem? FileItemOf(object source)
    {
        var current = source as DependencyObject;

        while (current is not null and not ListBoxItem)
        {
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return current as ListBoxItem;
    }
}
