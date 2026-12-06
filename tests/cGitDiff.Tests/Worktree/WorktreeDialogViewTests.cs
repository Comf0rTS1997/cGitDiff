using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Worktree;
using cGitDiff.Tests.App;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

/// <summary>Lays out the Add worktree dialog body with a real view model and checks it against the demo, never showing a window.</summary>
[Collection(WpfCollection.Name)]
public sealed class WorktreeDialogViewTests
{
    private const double LayoutWidth = 760;
    private const double LayoutHeight = 900;
    private const double SameRowTolerance = 1;
    private const string BranchHint = "Branches already checked out in a worktree are not listed — git allows each branch in one worktree only.";
    private const string FolderHint = "Sibling folders keep worktrees easy to find.";
    private const string SwitchText = "Switch the window to it";
    private const string LockText = "Lock (protect from prune, e.g. on a removable drive)";

    private readonly WpfAppFixture wpf;

    public WorktreeDialogViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    private static WorktreeAddDialogViewModel Dialog(WorktreeBranchMode mode)
    {
        return new WorktreeAddDialogViewModel(["feature/a", "hotfix"], ["main", "feature/a", "hotfix"], "repo", Path.Combine(Path.GetTempPath(), "work"), mode, "feature/a", "HEAD");
    }

    private static async Task<WorktreeAddDialogContent> LayOutAsync(WorktreeAddDialogViewModel viewModel)
    {
        return await LayOutAsync(viewModel, false);
    }

    private static async Task<WorktreeAddDialogContent> LayOutAsync(WorktreeAddDialogViewModel viewModel, bool unlimitedWidth)
    {
        var content = new WorktreeAddDialogContent { DataContext = viewModel };
        if (unlimitedWidth && content.Content is FrameworkElement root)
        {
            root.MaxWidth = double.PositiveInfinity;
        }

        content.Measure(new Size(LayoutWidth, LayoutHeight));
        content.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        content.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        return content;
    }

    private static List<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(All<T>(child));
        }

        return found;
    }

    private static bool IsShown(UIElement element, UIElement root)
    {
        for (DependencyObject? node = element; node is not null && !ReferenceEquals(node, root); node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static TextBlock ShownText(DependencyObject content, string text)
    {
        var block = All<TextBlock>(content).FirstOrDefault(candidate => candidate.Text == text);
        Assert.NotNull(block);
        Assert.True(IsShown(block, (UIElement)content), $"'{text}' is in the dialog but hidden.");
        return block;
    }

    [Fact]
    public Task TheBranchAndFolderFields_CarryTheDemoHints() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();

        var content = await LayOutAsync(Dialog(WorktreeBranchMode.Existing));

        ShownText(content, BranchHint);
        ShownText(content, FolderHint);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheBranchHint_ShowsOnlyWhileAnExistingBranchIsPicked() => wpf.RunAsync(async () =>
    {
        var content = await LayOutAsync(Dialog(WorktreeBranchMode.New));

        var hint = All<TextBlock>(content).First(candidate => candidate.Text == BranchHint);

        Assert.False(IsShown(hint, content));
    });

    [Fact]
    public Task TheFolderBox_UsesTheCodeFont() => wpf.RunAsync(async () =>
    {
        var viewModel = Dialog(WorktreeBranchMode.Existing);
        var content = await LayOutAsync(viewModel);

        var box = All<TextBox>(content).First(candidate => candidate.Text == viewModel.Folder);

        Assert.Equal((FontFamily)Application.Current.Resources["CodeFontFamily"], box.FontFamily);
    });

    [Fact]
    public Task TheDialog_IsTheDemosWideSize() => wpf.RunAsync(async () =>
    {
        var content = await LayOutAsync(Dialog(WorktreeBranchMode.Existing));

        Assert.Equal((double)Application.Current.Resources["DialogWideContentWidth"], ((FrameworkElement)content.Content).ActualWidth, 0.5);
    });

    [Fact]
    public Task TheFieldLabels_AreThirteenPixelInk_TheIntroDimInk_AndTheHintsDimmest() => wpf.RunAsync(async () =>
    {
        var content = await LayOutAsync(Dialog(WorktreeBranchMode.Existing));

        var label = ShownText(content, "Folder");
        var intro = All<TextBlock>(content).First(candidate => candidate.Text.StartsWith("A worktree is another folder", StringComparison.Ordinal));
        var hint = ShownText(content, FolderHint);

        Assert.Equal((double)Application.Current.Resources["FontSizeRow"], label.FontSize);
        Assert.Equal(((SolidColorBrush)Application.Current.Resources["T1Brush"]).Color, ((SolidColorBrush)label.Foreground).Color);
        Assert.Equal((double)Application.Current.Resources["FontSizeRow"], intro.FontSize);
        Assert.Equal(((SolidColorBrush)Application.Current.Resources["T2Brush"]).Color, ((SolidColorBrush)intro.Foreground).Color);
        Assert.Equal((double)Application.Current.Resources["FontSizeCaption"], hint.FontSize);
        Assert.Equal(((SolidColorBrush)Application.Current.Resources["T3Brush"]).Color, ((SolidColorBrush)hint.Foreground).Color);
    });

    [Fact]
    public Task TheStartCommit_ShowsAsAReadOnlyLine_WithAMonoShortId() => wpf.RunAsync(async () =>
    {
        var viewModel = new WorktreeAddDialogViewModel(["a"], ["a"], "repo", Path.Combine(Path.GetTempPath(), "work"), WorktreeBranchMode.New, null, "abcdef0123")
        {
            StartSummary = new cGitDiff.Picker.PickerCommitSummary("abcdef0", "Fix the crash on open", false),
        };
        var content = await LayOutAsync(viewModel);

        var sha = ShownText(content, "abcdef0");
        ShownText(content, "Fix the crash on open");

        Assert.Equal((FontFamily)Application.Current.Resources["MonoFontFamily"], sha.FontFamily);
        Assert.DoesNotContain(All<TextBox>(content), box => box.Text == "abcdef0123" && IsShown(box, content));
    });

    [Fact]
    public Task TheTwoOptions_SitSideBySideOnOneRow_WithTheDemoWording() => wpf.RunAsync(async () =>
    {
        var content = await LayOutAsync(Dialog(WorktreeBranchMode.Existing), true);

        var switchBox = All<CheckBox>(content).Single(candidate => Equals(candidate.Content, SwitchText));
        var lockBox = All<CheckBox>(content).Single(candidate => Equals(candidate.Content, LockText));
        var switchAt = switchBox.TranslatePoint(default, content);
        var lockAt = lockBox.TranslatePoint(default, content);

        Assert.InRange(Math.Abs(switchAt.Y - lockAt.Y), 0, SameRowTolerance);
        Assert.True(lockAt.X > switchAt.X + switchBox.ActualWidth - SameRowTolerance, "The Lock option starts after the Switch option ends.");
    });

    [Fact]
    public Task TheLockReasonBox_StaysUnderTheOptionsRow_WhileLockIsTicked() => wpf.RunAsync(async () =>
    {
        var viewModel = Dialog(WorktreeBranchMode.Existing);
        viewModel.LockWorktree = true;
        var content = await LayOutAsync(viewModel);

        var lockBox = All<CheckBox>(content).Single(candidate => Equals(candidate.Content, LockText));
        var reason = All<Wpf.Ui.Controls.TextBox>(content).Single(candidate => candidate.PlaceholderText == "Reason (optional)");

        Assert.True(IsShown(reason, content));
        Assert.True(reason.TranslatePoint(default, content).Y > lockBox.TranslatePoint(default, content).Y);
    });
}
