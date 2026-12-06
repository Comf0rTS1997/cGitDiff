using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Changes;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Changes;

/// <summary>What the Changes views are made of: the shared components and the demo's sizes, checked on laid-out views that are never shown.</summary>
[Collection(WpfCollection.Name)]
public sealed class ChangesLookViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public ChangesLookViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_list_and_diff_columns_use_the_demo_widths() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        Grid root = Assert.IsType<Grid>(page.Content);
        Assert.Equal(380, root.ColumnDefinitions[0].Width.Value);
        Assert.Equal(220, root.ColumnDefinitions[0].MinWidth);
        Assert.Equal(320, root.ColumnDefinitions[2].MinWidth);
        GridSplitter splitter = Descendants<GridSplitter>(page).Single();
        Assert.Equal(16, splitter.KeyboardIncrement);
    });

    [Fact]
    public Task The_splitter_wears_the_shared_vertical_split_style() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        GridSplitter splitter = Descendants<GridSplitter>(page).Single();

        Assert.Same(Application.Current.FindResource("PaneVSplitStyle"), splitter.Style);
    });

    [Fact]
    public Task The_option_check_boxes_use_the_demo_wording_and_the_tooltip_names_no_verify() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        CheckBox[] boxes = [.. Descendants<CheckBox>(page)];

        Assert.Equal(["Amend", "Sign-off", "Skip hooks"], boxes.Select(box => (string)box.Content).ToArray());
        CheckBox skip = boxes.Single(box => (string)box.Content == "Skip hooks");
        Assert.Contains("--no-verify", (string)skip.ToolTip, StringComparison.Ordinal);
        Assert.Equal((double)Application.Current.FindResource("FontSizeRow"), skip.FontSize);
    });

    [Fact]
    public Task The_three_options_sit_on_one_row_and_the_description_box_is_three_lines_tall() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        CheckBox[] boxes = [.. Descendants<CheckBox>(page)];
        double[] tops = [.. boxes.Select(box => box.TranslatePoint(new Point(0, 0), page).Y)];
        System.Windows.Controls.TextBox description = Descendants<System.Windows.Controls.TextBox>(page).Single(box => box.AcceptsReturn);

        Assert.Equal(3, boxes.Length);
        Assert.All(tops, top => Assert.Equal(tops[0], top));
        Assert.Equal((double)Application.Current.FindResource("TextAreaMinHeight"), description.ActualHeight);
    });

    [Fact]
    public Task The_required_hint_shows_under_the_summary_box_only_after_commit_was_pressed_with_no_summary() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);
        Func<TextBlock?> hint = () => Descendants<TextBlock>(page).SingleOrDefault(text => text.Text == vm.Commit.SummaryRequiredHint);

        Assert.False(IsShown(hint()!));

        await vm.Commit.CommitCommand.ExecuteAsync(null);
        await LayOutAsync(page);

        Assert.True(IsShown(hint()!));
        Assert.Same(Application.Current.FindResource("ChangesSummaryHintStyle"), hint()!.Style);
    });

    [Fact]
    public Task The_clean_page_offers_View_history_and_it_goes_to_history() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        Button history = Descendants<Button>(page).Single(button => button.Content is "View history");
        Assert.True(IsShown(history));
        history.Command.Execute(null);

        Assert.Equal(WorkspacePageKeys.History, Assert.Single(host.Navigator.Navigations).Key);
        Assert.Contains(Descendants<TextBlock>(page), text => text.Text == "Working tree clean");
    });

    [Fact]
    public Task The_conflict_card_has_the_demo_texts_and_the_resolver_button() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        TextBlock[] texts = [.. Descendants<TextBlock>(page).Where(IsShown)];

        Assert.Contains(texts, text => text.Text == "c.txt has conflicts");
        Assert.Contains(texts, text => text.Text == "Pick ours, theirs or both for each conflicting chunk.");
        Assert.Contains(Descendants<Button>(page), button => IsShown(button) && button.Content is "Open conflict resolver");
    });

    [Fact]
    public Task The_list_and_tree_switch_is_one_segmented_control_with_the_active_side_on() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        RadioButton list = Descendants<RadioButton>(page).Single(radio => (string?)radio.ToolTip == "List");
        RadioButton tree = Descendants<RadioButton>(page).Single(radio => (string?)radio.ToolTip == "Tree");
        Assert.Same(Application.Current.FindResource("SegRadioStyle"), list.Style);
        Assert.Equal(Wpf.Ui.Controls.SymbolRegular.TextBulletListLtr24, Assert.IsType<Wpf.Ui.Controls.SymbolIcon>(list.Content).Symbol);
        Assert.True(list.IsChecked);
        Assert.False(tree.IsChecked);

        tree.Command.Execute(null);
        await LayOutAsync(page);

        Assert.True(tree.IsChecked);
        Assert.False(list.IsChecked);
        Assert.Equal(list.GroupName, tree.GroupName);
    });

    [Fact]
    public Task File_rows_draw_their_status_as_the_shared_badge_with_the_letter_as_tag() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status(
            "main",
            ChangesEntries.Staged("s.cs"),
            ChangesEntries.Renamed("new.cs", "old.cs"),
            ChangesEntries.Untracked("u.cs"),
            ChangesEntries.Conflicted("c.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        object badgeStyle = Application.Current.FindResource("StatusBadgeStyle");
        Border[] badges = [.. Descendants<Border>(page).Where(border => ReferenceEquals(border.Style, badgeStyle) && IsInAFileRow(border))];

        Assert.Equal(["?", "M", "R", "U"], badges.Select(badge => (string)badge.Tag).Order(StringComparer.Ordinal).ToArray());
        Assert.All(badges, badge => Assert.Equal(badge.Tag, Assert.IsType<TextBlock>(badge.Child).Text));
    });

    [Fact]
    public Task The_primary_row_is_the_selected_row_of_the_shared_list_style_and_shows_its_stage_button() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.cs"), ChangesEntries.Unstaged("b.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        ListBoxItem[] containers = [.. Descendants<ListBoxItem>(page)];
        ListBoxItem primary = containers.Single(container => container.DataContext is ChangesFileItem { IsPrimary: true });
        ListBoxItem other = containers.Single(container => container.DataContext is ChangesFileItem { IsPrimary: false });

        Assert.True(primary.IsSelected);
        Assert.False(other.IsSelected);
        Assert.False(primary.Focusable);
        Assert.Equal(Visibility.Visible, ActionGrid(primary).Visibility);
        Assert.Equal(Visibility.Collapsed, ActionGrid(other).Visibility);
        Button stage = Descendants<Button>(primary).Single(button => IsShown(button) && button.CommandParameter is ChangesFileItem);
        Assert.Same(Application.Current.FindResource("IbSmStyle"), stage.Style);
        Assert.Equal(Visibility.Visible, Assert.IsType<Border>(primary.Template.FindName("Bar", primary)).Visibility);
        Assert.Equal(Visibility.Collapsed, Assert.IsType<Border>(other.Template.FindName("Bar", other)).Visibility);
        Assert.Same(Application.Current.FindResource("SelBrush"), Assert.IsType<Border>(primary.Template.FindName("Row", primary)).Background);
    });

    [Fact]
    public Task Every_group_header_button_has_an_icon_element_of_its_own() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.cs"), ChangesEntries.Staged("s.cs"), ChangesEntries.Unstaged("u.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        object bulkStyle = Application.Current.FindResource("ChangesBulkButtonStyle");
        Wpf.Ui.Controls.Button[] bulk = [.. Descendants<Wpf.Ui.Controls.Button>(page).Where(button => ReferenceEquals(button.Style, bulkStyle) && IsShown(button))];

        Assert.Equal(2, bulk.Length);
        Assert.Equal(
            [Wpf.Ui.Controls.SymbolRegular.Subtract16, Wpf.Ui.Controls.SymbolRegular.Add16],
            bulk.Select(button => Assert.IsType<Wpf.Ui.Controls.SymbolIcon>(button.Icon).Symbol).ToArray());
        Assert.All(bulk, button => Assert.NotNull(VisualTreeHelper.GetParent(Assert.IsAssignableFrom<DependencyObject>(button.Icon))));
    });

    [Fact]
    public Task Group_headers_are_plain_cells_and_the_first_one_has_no_rule() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.cs"), ChangesEntries.Unstaged("u.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        ListBoxItem[] headers = [.. Descendants<ListBoxItem>(page).Where(container => container.DataContext is ChangesGroupHeaderItem)];

        Assert.Equal(2, headers.Length);
        Assert.All(headers, header => Assert.Same(Application.Current.FindResource("ChangesPlainRowTemplate"), header.Template));
        Border firstRule = Descendants<Border>(headers[0]).First(border => border.DataContext is ChangesGroupHeaderItem);
        Border secondRule = Descendants<Border>(headers[1]).First(border => border.DataContext is ChangesGroupHeaderItem);
        Assert.Equal(new Thickness(0), firstRule.BorderThickness);
        Assert.Equal(1, secondRule.BorderThickness.Top);
    });

    private static bool IsShown(UIElement element)
    {
        // IsVisible is false in a view that was never put in a window, so walk the Visibility of the chain instead.
        for (DependencyObject? node = element; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static Grid ActionGrid(ListBoxItem container)
    {
        return Descendants<Grid>(container).Single(grid => grid.Style == Application.Current.FindResource("ChangesRowActionStyle"));
    }

    // The diff header under the list draws the same badge for the selected file, so only the badges of the list rows are counted.
    private static bool IsInAFileRow(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ListBoxItem or TreeViewItem)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }
}
