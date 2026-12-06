using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.AppModes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Lfs;
using cGitDiff.Patch;
using cGitDiff.RepoSettings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Lfs;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.RepoSettings;

/// <summary>Lays out the settings views and dialogs with real view models holding data, unshown, and fails on any binding or resource warning.</summary>
[Collection(WpfCollection.Name)]
public sealed class RepoSettingsViewBindingTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;
    private readonly RepoSettingsTestKit kit = new();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public RepoSettingsViewBindingTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("fetch", "origin");
        repo.Branch("feature");
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
        kit.Dispose();
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public Task The_branches_section_renders_rows_with_their_drop_downs() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsBranchesView { DataContext = viewModel };

        await LayOutAsync(view);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_default_branch_row_shows_the_box_the_note_and_the_stale_text_in_the_small_dim_style() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "gone");
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsBranchesView { DataContext = viewModel };

        await LayOutAsync(view);

        ComboBox box = Assert.Single(FindAll<ComboBox>(view), combo => System.Windows.Automation.AutomationProperties.GetName(combo) == "Default branch");
        Assert.Same(Application.Current.FindResource("ComboBoxSmallStyle"), box.Style);
        Assert.Equal("gone", ((RepoSettingsDefaultBranchOption)box.SelectedItem).Label);
        Assert.Contains(FindAll<TextBlock>(view), text => text.Text == "Default branch");
        Assert.Contains(FindAll<TextBlock>(view), text => text.Text == "Highlighted in Global; also the base for Compare.");
        TextBlock stale = Assert.Single(FindAll<TextBlock>(view), text => text.Text == "gone (configured branch not found; using main)");
        Assert.Equal(Visibility.Visible, stale.Visibility);
        Assert.Same(Application.Current.FindResource("WarnBrush"), stale.Foreground);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_default_branch_stale_text_is_hidden_while_the_setting_is_fine() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsBranchesView { DataContext = viewModel };

        await LayOutAsync(view);

        TextBlock warning = Assert.Single(FindAll<TextBlock>(view), text => ReferenceEquals(text.Style, Application.Current.FindResource("RepoSettingsWarningNoteStyle")));
        Assert.Equal(Visibility.Collapsed, warning.Visibility);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_remotes_section_renders_rows_and_the_empty_state() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsRemotesView { DataContext = viewModel };
        await LayOutAsync(view);

        using TempRepo lonely = TempRepo.Init();
        lonely.CommitFile("a.txt", "x\n", "x");
        await viewModel.LoadAsync(await kit.OpenAsync(lonely), CancellationToken.None);
        await LayOutAsync(view);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_identity_section_renders_the_fields_and_an_error() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        viewModel.Name = "--bad";
        var view = new RepoSettingsIdentityView { DataContext = viewModel };

        await LayOutAsync(view);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_lfs_section_renders_patterns_locks_and_every_message() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var lfs = new FakeLfsService { LocksError = "server unreachable" };
        lfs.Patterns.Add(new LfsPattern("*.psd", ".gitattributes", true));
        lfs.Locks.Add(new LfsLock("1", "a.psd", "Alice", false, DateTimeOffset.Now));
        lfs.Locks.Add(new LfsLock("2", "b.psd", "me", true, null));
        var viewModel = new RepoSettingsLfsViewModel(lfs, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsLfsView { DataContext = viewModel };
        await LayOutAsync(view);

        lfs.Status = LfsStatus.Unavailable("git: 'lfs' is not a git command.");
        await viewModel.LoadAsync(context, CancellationToken.None);
        await LayOutAsync(view);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_window_maps_each_section_to_its_view_through_the_data_templates() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        var window = scope.ServiceProvider.GetRequiredService<RepoSettingsWindow>();
        try
        {
            window.Start(context);
            var viewModel = Assert.IsType<RepoSettingsViewModel>(window.DataContext);

            foreach (RepoSettingsSectionViewModel section in viewModel.Sections)
            {
                viewModel.SelectedSection = section;
                await viewModel.LoadSelectedCommand.ExecutionTask!;
                await LayOutAsync(Root(window));

                Assert.False(section.IsLoading);
                Assert.Null(section.Error);
                Assert.NotNull(FindDescendant(Root(window), section.GetType().Name.Replace("ViewModel", "View")));
            }
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_add_remote_and_apply_patch_dialogs_render_their_view_models() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var remote = new RepoSettingsRemoteDialogViewModel(["origin"]) { Name = "origin", Url = "-x" };
        var remoteContent = new ContentControl { Content = remote };
        await LayOutAsync(remoteContent);

        RepoContext context = await kit.OpenAsync(repo);
        var patch = new PatchDialogViewModel(new cGitDiff.Core.Patch.PatchService(GitTestContext.Shared.Clients, new RepoStateReader()), new NoFiles(), context, TimeSpan.Zero)
        {
            PatchFile = Path.Combine(repo.Root, "missing.patch"),
        };
        await patch.CheckTask;
        var patchContent = new ContentControl { Content = patch };
        await LayOutAsync(patchContent);

        Assert.True(patch.HasProblem);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task An_open_window_follows_the_bisect_gate_in_its_controls_tooltips_and_banner() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var gate = scope.ServiceProvider.GetRequiredService<IAppModeGate>();
        repo.Git("config", "--local", "user.name", "Local Person");
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        var window = scope.ServiceProvider.GetRequiredService<RepoSettingsWindow>();
        try
        {
            window.Start(context);
            var viewModel = Assert.IsType<RepoSettingsViewModel>(window.DataContext);
            await viewModel.LoadSelectedCommand.ExecutionTask!;
            await LayOutAsync(Root(window));
            await AssertGateAsync(window, viewModel, gate, viewModel.Sections[0], _ =>
            {
            });
            await AssertGateAsync(window, viewModel, gate, viewModel.Sections[1], _ =>
            {
            });
            await AssertGateAsync(window, viewModel, gate, viewModel.Sections[2], section => ((RepoSettingsIdentityViewModel)section).Name = "Changed Name");
            await AssertGateAsync(window, viewModel, gate, viewModel.Sections[3], _ =>
            {
            });
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    private static async Task AssertGateAsync(Window window, RepoSettingsViewModel viewModel, IAppModeGate gate, RepoSettingsSectionViewModel section, Action<RepoSettingsSectionViewModel> arrange)
    {
        const string reason = "Not available in bisect mode";
        viewModel.SelectedSection = section;
        await viewModel.LoadSelectedCommand.ExecutionTask!;
        arrange(section);
        await LayOutAsync(Root(window));
        FrameworkElement root = Root(window);
        IReadOnlyList<FrameworkElement> writes = WriteControlsOf(root);
        Assert.NotEmpty(writes);
        Assert.All(writes, control => Assert.True(control.IsEnabled, control.GetType().Name));
        Assert.All(FindAll<TextBlock>(root).Where(text => text.Text.StartsWith(reason, StringComparison.Ordinal)), text => Assert.Equal(Visibility.Collapsed, text.Visibility));

        gate.SetMode(AppMode.Bisect);
        await LayOutAsync(root);

        Assert.All(writes, control => Assert.False(control.IsEnabled, control.GetType().Name));
        Assert.All(writes, control => Assert.Equal(reason, control.ToolTip));
        TextBlock banner = Assert.Single(FindAll<TextBlock>(root), text => text.Text.StartsWith(reason, StringComparison.Ordinal));
        Assert.Equal(Visibility.Visible, banner.Visibility);

        gate.SetMode(AppMode.Normal);
        await LayOutAsync(root);

        Assert.All(writes, control => Assert.True(control.IsEnabled, control.GetType().Name));
        Assert.Equal(Visibility.Collapsed, banner.Visibility);
    }

    /// <summary>The controls that change something: the default branch and upstream drop-downs and the buttons and fields of the section on show.</summary>
    private static IReadOnlyList<FrameworkElement> WriteControlsOf(FrameworkElement root)
    {
        string[] writeButtons = ["Add remote…", "Edit URL…", "Rename…", "Prune", "Remove…", "Save for this repository", "Use global identity", "Track pattern…", "Untrack", "Unlock", "Force unlock…"];
        var controls = new List<FrameworkElement>();
        controls.AddRange(FindAll<ComboBox>(root).Where(combo => System.Windows.Automation.AutomationProperties.GetName(combo) is "Upstream" or "Default branch"));
        controls.AddRange(FindAll<Wpf.Ui.Controls.Button>(root).Where(button => button.Content is string text && writeButtons.Contains(text)));
        controls.AddRange(FindAll<Wpf.Ui.Controls.TextBox>(root).Where(box => System.Windows.Automation.AutomationProperties.GetName(box) is "Name" or "Email"));
        return controls;
    }

    private static List<T> FindAll<T>(DependencyObject parent)
        where T : DependencyObject
    {
        var found = new List<T>();

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);

            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(FindAll<T>(child));
        }

        return found;
    }

    [Fact]
    public Task A_very_long_branch_list_realizes_only_the_visible_rows() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var viewModel = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        IReadOnlyList<string> choices = [RepoSettingsBranchRow.NoUpstreamChoice, "origin/main"];
        viewModel.Rows = [.. Enumerable.Range(0, 5000).Select(index => new RepoSettingsBranchRow($"branch-{index}", false, null, false, 0, 0, choices, new CountingCommand()))];
        var view = new RepoSettingsBranchesView { DataContext = viewModel };

        await LayOutAsync(view);

        Assert.InRange(FindAll<ComboBox>(view).Count, 1, 100);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_navigation_rows_are_the_shared_list_rows_with_the_picked_one_selected() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        var window = scope.ServiceProvider.GetRequiredService<RepoSettingsWindow>();
        try
        {
            window.Start(context);
            var viewModel = Assert.IsType<RepoSettingsViewModel>(window.DataContext);
            await viewModel.LoadSelectedCommand.ExecutionTask!;
            await LayOutAsync(Root(window));

            ListBox navigation = Assert.Single(FindAll<ListBox>(Root(window)), list => System.Windows.Automation.AutomationProperties.GetName(list) == "Sections");
            List<ListBoxItem> rows = FindAll<ListBoxItem>(navigation);

            Assert.Equal(4, rows.Count);
            Assert.All(rows, row => Assert.Equal(LayoutRounding.Round(row, Size("ListRowHeight")), row.ActualHeight));
            Assert.Single(rows, row => row.IsSelected);
            Assert.Null(Application.Current.TryFindResource("RepoSettingsNavItemStyle"));
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_remote_and_identity_buttons_wear_the_shared_small_button_styles() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        repo.Git("config", "--local", "user.name", "Local Person");
        RepoContext context = await kit.OpenAsync(repo);
        var remotes = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        await remotes.LoadAsync(context, CancellationToken.None);
        var remotesView = new RepoSettingsRemotesView { DataContext = remotes };
        var identity = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
        await identity.LoadAsync(context, CancellationToken.None);
        var identityView = new RepoSettingsIdentityView { DataContext = identity };

        await LayOutAsync(remotesView);
        await LayOutAsync(identityView);

        AssertSmall(remotesView, "Edit URL…", ControlAppearance.Secondary);
        AssertSmall(remotesView, "Rename…", ControlAppearance.Secondary);
        AssertSmall(remotesView, "Prune", ControlAppearance.Secondary);
        AssertSmall(remotesView, "Remove…", ControlAppearance.Transparent);
        AssertSmall(remotesView, "Add remote…", ControlAppearance.Primary);
        AssertSmall(identityView, "Save for this repository", ControlAppearance.Primary);
        AssertSmall(identityView, "Use global identity", ControlAppearance.Transparent);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_lfs_buttons_wear_the_shared_small_and_icon_button_styles() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var lfs = new FakeLfsService();
        lfs.Patterns.Add(new LfsPattern("*.psd", ".gitattributes", false));
        lfs.Locks.Add(new LfsLock("1", "a.psd", "me", true, DateTimeOffset.Now));
        lfs.Locks.Add(new LfsLock("2", "b.psd", "Alice", false, DateTimeOffset.Now));
        var viewModel = new RepoSettingsLfsViewModel(lfs, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsLfsView { DataContext = viewModel };

        await LayOutAsync(view);

        AssertSmall(view, "Untrack", ControlAppearance.Transparent);
        AssertSmall(view, "Track pattern…", ControlAppearance.Primary);
        AssertSmall(view, "Unlock", ControlAppearance.Secondary);
        AssertSmall(view, "Force unlock…", ControlAppearance.Transparent);
        Wpf.Ui.Controls.Button refresh = Assert.Single(FindAll<Wpf.Ui.Controls.Button>(view), button => System.Windows.Automation.AutomationProperties.GetName(button) == "Refresh locks");
        Assert.Equal(Size("IconButtonSmallSize"), refresh.Width);
        Assert.Equal(Size("IconButtonSmallSize"), refresh.Height);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_apply_patch_dialog_shows_its_files_in_a_card_before_the_modes_with_demo_labels() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var patch = new PatchDialogViewModel(new cGitDiff.Core.Patch.PatchService(GitTestContext.Shared.Clients, new RepoStateReader()), new NoFiles(), context, TimeSpan.Zero);
        var host = new ContentControl { Content = patch };

        await LayOutAsync(host);

        ItemsControl files = Assert.Single(FindAll<ItemsControl>(host), list => System.Windows.Automation.AutomationProperties.GetName(list) == "Files in the patch");
        RadioButton firstMode = FindAll<RadioButton>(host).First();
        double filesTop = files.TranslatePoint(new Point(0, 0), host).Y;
        double modeTop = firstMode.TranslatePoint(new Point(0, 0), host).Y;
        Assert.True(filesTop < modeTop, "The file list comes before the Apply as options.");
        Border card = FindCard(files);
        Assert.Same(Application.Current.FindResource("CardBrush"), card.Background);
        Assert.Same(Application.Current.FindResource("StrokeBrush"), card.BorderBrush);
        IEnumerable<TextBlock> labels = FindAll<TextBlock>(host).Where(text => text.Text is "Patch file" or "Apply as");
        Assert.Equal(2, labels.Count());
        Assert.All(labels, label => Assert.Equal(Size("FontSizeRow"), label.FontSize));
        Wpf.Ui.Controls.TextBox box = Assert.Single(FindAll<Wpf.Ui.Controls.TextBox>(host));
        Assert.Equal(Application.Current.FindResource("MonoFontFamily"), box.FontFamily);
        Assert.Contains(FindAll<TextBlock>(host), text => text.Text.StartsWith("A .patch or .diff file", StringComparison.Ordinal));
        Assert.Equal(["Changes in the working tree (git apply)", "Changes, staged (git apply --index)", "A commit with its author and message (git am)"], FindAll<RadioButton>(host).Select(radio => radio.Content));
        Assert.Empty(trace.Messages);
    });

    private static Border FindCard(DependencyObject from)
    {
        DependencyObject? current = VisualTreeHelper.GetParent(from);

        while (current is not null and not Border { Background: not null })
        {
            current = VisualTreeHelper.GetParent(current);
        }

        return (Border)current!;
    }

    [Fact]
    public Task The_lock_icon_is_plain_text_color_and_the_detail_line_tells_who_holds_the_lock() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        RepoContext context = await kit.OpenAsync(repo);
        var lfs = new FakeLfsService();
        lfs.Locks.Add(new LfsLock("1", "a.psd", "me", true, null));
        lfs.Locks.Add(new LfsLock("2", "b.psd", "Alice", false, null));
        var viewModel = new RepoSettingsLfsViewModel(lfs, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        await viewModel.LoadAsync(context, CancellationToken.None);
        var view = new RepoSettingsLfsView { DataContext = viewModel };

        await LayOutAsync(view);

        List<Wpf.Ui.Controls.SymbolIcon> locks = FindAll<Wpf.Ui.Controls.SymbolIcon>(view).Where(icon => icon.Symbol == Wpf.Ui.Controls.SymbolRegular.LockClosed24).ToList();
        Assert.Equal(2, locks.Count);
        Assert.All(locks, icon => Assert.Same(Application.Current.FindResource("T1Brush"), icon.Foreground));
        Assert.Contains(FindAll<TextBlock>(view), text => text.Text == "You");
        Assert.Contains(FindAll<TextBlock>(view), text => text.Text == "Alice");
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_navigation_list_sits_in_a_border_that_draws_the_right_divider() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        var window = scope.ServiceProvider.GetRequiredService<RepoSettingsWindow>();
        try
        {
            window.Start(context);
            var viewModel = Assert.IsType<RepoSettingsViewModel>(window.DataContext);
            await viewModel.LoadSelectedCommand.ExecutionTask!;
            await LayOutAsync(Root(window));

            ListBox navigation = Assert.Single(FindAll<ListBox>(Root(window)), list => System.Windows.Automation.AutomationProperties.GetName(list) == "Sections");
            var divider = Assert.IsType<Border>(VisualTreeHelper.GetParent(navigation));

            Assert.Equal(Application.Current.FindResource("StrokeRight"), divider.BorderThickness);
            Assert.Same(Application.Current.FindResource("DividerBrush"), divider.BorderBrush);
            Assert.Equal(new Thickness(0), navigation.BorderThickness);
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    private static void AssertSmall(DependencyObject root, string content, ControlAppearance appearance)
    {
        Wpf.Ui.Controls.Button button = Assert.Single(FindAll<Wpf.Ui.Controls.Button>(root), candidate => candidate.Content is string text && text == content);
        Assert.Equal(Size("ControlHeightSmall"), button.Height);
        Assert.Equal(appearance, button.Appearance);
    }

    private static double Size(string key)
    {
        return (double)Application.Current.FindResource(key);
    }

    private static FrameworkElement Root(Window window)
    {
        window.ApplyTemplate();
        return (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
    }

    private static FrameworkElement? FindDescendant(DependencyObject parent, string typeName)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);

            if (child is FrameworkElement element && element.GetType().Name == typeName)
            {
                return element;
            }

            if (FindDescendant(child, typeName) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private sealed class NoFiles : cGitDiff.Platform.IPlatformFileDialogService
    {
        public string? PickFolder(string title) => null;

        public string? PickFileToOpen(string title, string filter) => null;

        public string? PickFileToSave(string title, string suggestedName, string filter) => null;
    }
}
