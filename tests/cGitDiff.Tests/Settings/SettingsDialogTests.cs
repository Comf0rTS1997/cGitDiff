using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Diff;
using cGitDiff.Dialogs;
using cGitDiff.Settings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Palette;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Settings;

/// <summary>Settings is the demo's dialog: flat cards in five groups, every setting kept, written only when the dialog is saved.</summary>
[Collection(WpfCollection.Name)]
public sealed class SettingsDialogTests : IDisposable
{
    private static readonly string[] EverySetting =
    [
        "Theme", "Animations", "Code font", "Code font size", "Tab width", "Show whitespace",
        "Search shortcut",
        "Default view", "Collapse unchanged regions by default", "Context lines", "Ignore whitespace", "Word-level highlights", "Syntax highlighting", "Large diff threshold",
        "Git executable", "Git LFS", "Auto-fetch", "Pull default", "Prune on fetch", "Sign commits", "Write git's commit-graph file after History opens",
        "External diff tool", "External merge tool",
        "Protected branches", "Confirm discard", "Confirm clean", "Confirm branch delete", "Confirm delete on server", "Confirm force push",
        "Confirm stash drop", "Hard reset confirmation",
    ];

    private readonly WpfAppFixture wpf;

    public SettingsDialogTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheDialog_ShowsEverySetting_AsAFlatCardUnderOneOfFiveHeadings() => wpf.RunAsync(() =>
    {
        var resources = Application.Current.Resources;
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var content = Laid(new SettingsDialogContent { DataContext = scope.ServiceProvider.GetRequiredService<SettingsViewModel>() });
        var rows = All<SettingsRow>(content);

        Assert.Equal(EverySetting, rows.Select(row => row.Title));
        Assert.Equal(["Appearance", "Keyboard", "Diff", "Git", "Safety"], All<TextBlock>(content).Where(text => text.Text is "Appearance" or "Keyboard" or "Diff" or "Git" or "Safety").Select(text => text.Text));
        Assert.Equal(712, content.ActualWidth);
        var card = All<Border>(rows[0]).First(border => border.CornerRadius == new CornerRadius(8));
        Assert.Same(resources["CardBrush"], card.Background);
        Assert.Same(resources["StrokeBrush"], card.BorderBrush);
        Assert.Equal(new Thickness(16, 12, 16, 12), card.Padding);
        Assert.Equal(new Thickness(0, 0, 0, 8), rows[0].Margin);
        Assert.Empty(All<Wpf.Ui.Controls.CardExpander>(content));
    });

    [Fact]
    public Task TheNotes_UseTheDemosWording_AndTheCodeFontBoxShowsTheDefaultFamily() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var content = Laid(new SettingsDialogContent { DataContext = scope.ServiceProvider.GetRequiredService<SettingsViewModel>() });
        var rows = All<SettingsRow>(content).ToDictionary(row => row.Title, row => row.Description);

        Assert.Equal("What the Pull button does", rows["Pull default"]);
        Assert.Equal("C#, XAML/XML, Markdown", rows["Syntax highlighting"]);
        Assert.EndsWith("toggles", rows["Default view"]);
        var codeFont = All<ComboBox>(content).Single(box => box.IsEditable);
        Assert.Equal("Cascadia Mono", codeFont.Text);
    });

    [Fact]
    public Task TheAnimationsRow_SitsUnderTheme_WithTheThreeChoices_AndOnSelected() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var content = Laid(new SettingsDialogContent { DataContext = scope.ServiceProvider.GetRequiredService<SettingsViewModel>() });
        var rows = All<SettingsRow>(content);
        var row = rows[1];
        var choice = All<ComboBox>(row).Single();

        Assert.Equal("Theme", rows[0].Title);
        Assert.Equal("Animations", row.Title);
        Assert.Equal("On by default, even when Windows turns animations off", row.Description);
        Assert.Equal("Animations", AutomationProperties.GetName(choice));
        Assert.Equal(["On", "Use system setting", "Off"], choice.Items.OfType<SettingsOption<MotionPreference>>().Select(option => option.Label));
        Assert.Equal(MotionPreference.On, choice.SelectedValue);
        Assert.Equal((double)Application.Current.FindResource("SettingsChoiceWidth"), choice.Width);
    });

    [Fact]
    public Task TheControls_HaveTheDemosWidths() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var content = Laid(new SettingsDialogContent { DataContext = scope.ServiceProvider.GetRequiredService<SettingsViewModel>() });

        Assert.Equal(200, All<ComboBox>(content).First(box => !box.IsEditable).Width);
        Assert.Equal(280, All<Wpf.Ui.Controls.TextBox>(content).First(box => (string)box.GetValue(AutomationProperties.NameProperty) == "Protected branches").Width);
    });

    [Fact]
    public Task TheSearchShortcutRow_RecordsTheKeysPressedInItsBox_AndKeepsEnterAndEscFromTheDialog() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var viewModel = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
        var content = Laid(new SettingsDialogContent { DataContext = viewModel });
        var row = All<SettingsRow>(content).Single(candidate => candidate.Title == "Search shortcut");
        var box = All<Wpf.Ui.Controls.TextBox>(row).Single();
        var reset = All<Wpf.Ui.Controls.Button>(row).Single(button => Equals(button.Content, "Reset"));
        var keyboard = new PaletteTestKeyboard();

        Assert.Equal("Search shortcut", AutomationProperties.GetName(box));
        Assert.Equal((double)Application.Current.FindResource("SettingsChoiceWidth"), ((FrameworkElement)box.Parent).Width);
        Assert.Equal(box.TranslatePoint(default, row).X, All<ComboBox>(content).First().TranslatePoint(default, All<SettingsRow>(content)[0]).X, 0.5);
        Assert.True(box.IsReadOnly);
        Assert.Equal("Ctrl+Space", box.Text);

        Assert.True(keyboard.Press(box, Key.K, ModifierKeys.Control | ModifierKeys.Shift));
        Assert.Equal("Ctrl+Shift+K", box.Text);

        Assert.True(keyboard.Press(box, Key.Escape, ModifierKeys.None));
        Assert.Equal("Esc keeps its usual job", row.Description);
        Assert.True(keyboard.Press(box, Key.Enter, ModifierKeys.None));
        Assert.Equal("Ctrl+Shift+K", box.Text);
        Assert.Equal("Enter keeps its usual job", row.Description);
        Assert.False(keyboard.Press(box, Key.Tab, ModifierKeys.None));

        reset.Command.Execute(null);
        Assert.Equal("Ctrl+Space", box.Text);
        Assert.StartsWith("Opens search from anywhere in the window", row.Description, StringComparison.Ordinal);
    });

    [Fact]
    public Task SavingTheDialog_WritesTheEditedValues_AndCancellingWritesNothing() => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        var launcher = app.Provider.GetRequiredService<SettingsDialogLauncher>();
        var dialogs = new FakeDialogService
        {
            OnCustom = request => ((SettingsViewModel)((FrameworkElement)request.Content).DataContext).ContextLines = 25,
        };

        dialogs.CustomResult = false;
        await launcher.ShowAsync(dialogs);
        Assert.NotEqual(25, app.Provider.GetRequiredService<cGitDiff.Settings.ISettingsStore>().Get<DiffSettings>().ContextLines);

        dialogs.CustomResult = true;
        await launcher.ShowAsync(dialogs);

        var request = dialogs.Customs.Last();
        Assert.Equal("Settings", request.Title);
        Assert.Equal("Save", request.ConfirmText);
        Assert.Equal("Cancel", request.CancelText);
        Assert.Equal(25, app.Provider.GetRequiredService<cGitDiff.Settings.ISettingsStore>().Get<DiffSettings>().ContextLines);
        Assert.Empty(dialogs.Errors);
    });

    [Fact]
    public Task AFailureWhileOpening_IsShownAsAnError_NotLost() => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        var launcher = app.Provider.GetRequiredService<SettingsDialogLauncher>();
        var dialogs = new FakeDialogService { OnCustom = _ => throw new InvalidOperationException("broken") };

        await launcher.ShowAsync(dialogs);

        Assert.Equal("broken", Assert.Single(dialogs.Errors).Message);
    });

    private static FrameworkElement Laid(FrameworkElement element)
    {
        element.Measure(new Size(900, 6000));
        element.Arrange(new Rect(0, 0, element.DesiredSize.Width, element.DesiredSize.Height));
        element.UpdateLayout();
        return element;
    }

    private static List<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        Collect(root, found);
        return found;
    }

    private static void Collect<T>(DependencyObject parent, List<T> found)
        where T : DependencyObject
    {
        if (parent is T match)
        {
            found.Add(match);
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            Collect(VisualTreeHelper.GetChild(parent, index), found);
        }
    }
}
