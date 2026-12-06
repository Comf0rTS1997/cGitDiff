using System.Windows;
using System.Windows.Controls.Primitives;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Stash;
using cGitDiff.Themes;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>The window of one worktree; it only wires the services of its scope to its hosts and shows the menu.</summary>
public partial class ShellWindow : FluentWindow
{
    private readonly ShellViewModel viewModel;
    private readonly IMotionService motion;
    private readonly PaletteSearchHotkey searchHotkey;

    public ShellWindow(ShellViewModel viewModel, IDialogService dialogs, IToastService toasts, PaletteCommandRegistry registry, PaletteViewModel palette, PaletteSearchHotkey searchHotkey, StashToss stashToss, IMotionService motion)
    {
        this.viewModel = viewModel;
        this.motion = motion;
        this.searchHotkey = searchHotkey;
        DataContext = viewModel;
        InitializeComponent();
        ApplyMotion();
        motion.Changed += OnMotionChanged;
        PaletteHost.DataContext = palette;
        PaletteHost.Anchor = CommandBar.SearchAnchor;
        dialogs.AttachHost(DialogHost);
        toasts.AttachHost(SnackbarHost);
        ShellKeyBindings.Apply(this, registry.Commands, viewModel.Gate);
        searchHotkey.Attach(this);
        viewModel.MainMenuRequested += OnMainMenuRequested;
        TossHost.Attach(stashToss, new StashTossRenderingFrames());
        Closed += OnClosed;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        viewModel.MainMenuRequested -= OnMainMenuRequested;
        motion.Changed -= OnMotionChanged;
        searchHotkey.Detach();
        TossHost.Detach();
    }

    // A change of the Windows setting arrives on the thread that heard it, so the value is set on the thread of the window.
    private void OnMotionChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ApplyMotion);
            return;
        }

        ApplyMotion();
    }

    private void ApplyMotion()
    {
        MotionScope.SetAnimationsOn(this, motion.AreAnimationsOn);
    }

    private void OnMainMenuRequested(object? sender, EventArgs e)
    {
        var menu = MenuBuilder.BuildContextMenu(viewModel.BuildMainMenu());
        menu.PlacementTarget = CommandBar.MenuAnchor;
        menu.Placement = PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = PlaceUnderTheMenuButton;
        menu.IsOpen = true;
    }

    // The menu button sits at the right end, so the menu opens flush with its right edge instead of running off the window.
    private static CustomPopupPlacement[] PlaceUnderTheMenuButton(Size popupSize, Size targetSize, Point offset)
    {
        return [new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, targetSize.Height), PopupPrimaryAxis.Horizontal)];
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
        {
            await viewModel.OpenDroppedAsync(paths[0]);
        }
    }
}
