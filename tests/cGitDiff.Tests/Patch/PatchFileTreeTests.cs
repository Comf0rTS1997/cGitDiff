using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Repo;
using cGitDiff.FileTree;
using cGitDiff.Patch;
using cGitDiff.Platform;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Patch;

/// <summary>The read-only preview of the Apply patch dialog as a tree: folder rows over their files, and folders that collapse.</summary>
[Collection(WpfCollection.Name)]
public sealed class PatchFileTreeTests : IDisposable
{
    private const double LayoutWidth = 800;
    private const double LayoutHeight = 600;
    private const string PatchPath = "change.patch";

    private readonly WpfAppFixture wpf;

    public PatchFileTreeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_preview_shows_a_row_per_folder_with_its_files_under_it_and_a_folder_collapses_on_a_click() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var patches = new CheckedPatches([new PatchFileChange("src/b.cs", 2, 1, false), new PatchFileChange("top.txt", 1, 0, false), new PatchFileChange("src/a.cs", 0, 3, false)]);
        var dialog = new PatchDialogViewModel(patches, new NoFileDialogs(), FakeWorkspace.MakeRepo("patch-repo"), TimeSpan.Zero);
        var content = new PatchDialogContent { DataContext = dialog };
        dialog.PatchFile = PatchPath;
        await dialog.CheckTask;
        await LayOutAsync(content);
        ItemsControl list = Descendants<ItemsControl>(content).Single(control => System.Windows.Automation.AutomationProperties.GetName(control) == "Files in the patch");

        Assert.Equal(["[(root)]", "top.txt", "[src]", "src/a.cs", "src/b.cs"], Describe(list.Items.Cast<object>()));
        Assert.Contains(Descendants<TextBlock>(content), text => text.Text == "a.cs");
        Assert.DoesNotContain(Descendants<TextBlock>(content), text => text.Text == "src/a.cs");
        Assert.Equal(HeightOf(list, list.Items[1]!), HeightOf(list, list.Items[0]!));
        Assert.Equal((double)Application.Current.FindResource("CodeRowSize"), HeightOf(list, list.Items[0]!));

        FileTreeFolderRow src = list.Items.OfType<FileTreeFolderRow>().Single(folder => folder.Path == "src");
        Button toggle = Descendants<Button>(Assert.IsAssignableFrom<DependencyObject>(list.ItemContainerGenerator.ContainerFromItem(src))).Single();
        Assert.False(toggle.Focusable);
        toggle.Command.Execute(toggle.CommandParameter);
        await LayOutAsync(content);

        Assert.Equal(["[(root)]", "top.txt", "[src]"], Describe(list.Items.Cast<object>()));
        Assert.Equal(["src/b.cs", "top.txt", "src/a.cs"], dialog.Rows.Select(row => row.Path));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public async Task Checking_the_patch_again_shows_every_folder_expanded()
    {
        var patches = new CheckedPatches([new PatchFileChange("src/a.cs", 1, 1, false)]);
        var dialog = new PatchDialogViewModel(patches, new NoFileDialogs(), FakeWorkspace.MakeRepo("patch-repo"), TimeSpan.Zero);
        dialog.PatchFile = PatchPath;
        await dialog.CheckTask;
        FileTreeFolderRow src = dialog.FileTree.Rows.OfType<FileTreeFolderRow>().Single();
        src.ToggleCommand.Execute(src);
        Assert.Single(dialog.FileTree.Rows);

        dialog.IsCommit = true;
        await dialog.CheckTask;

        Assert.Equal(2, dialog.FileTree.Rows.Count);
        Assert.True(dialog.FileTree.Rows.OfType<FileTreeFolderRow>().Single().IsExpanded);
    }

    private static double HeightOf(ItemsControl list, object row)
    {
        return Assert.IsAssignableFrom<FrameworkElement>(list.ItemContainerGenerator.ContainerFromItem(row)).ActualHeight;
    }

    private static string[] Describe(IEnumerable<object> rows)
    {
        return [.. rows.Select(row => row switch
        {
            FileTreeFolderRow folder => "[" + folder.Name + "]",
            PatchPreviewRow file => file.Path,
            _ => row.GetType().Name,
        })];
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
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

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }

    private sealed class CheckedPatches(IReadOnlyList<PatchFileChange> files) : IPatchService
    {
        public Task<PatchCheckResult> CheckAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken)
        {
            return Task.FromResult(new PatchCheckResult(files, 1, true, null));
        }

        public Task<PatchApplyResult> ApplyAsync(RepoContext repo, string patchPath, PatchApplyMode mode, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AbortAmAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class NoFileDialogs : IPlatformFileDialogService
    {
        public string? PickFileToOpen(string title, string filter)
        {
            return null;
        }

        public string? PickFileToSave(string title, string suggestedName, string filter)
        {
            return null;
        }

        public string? PickFolder(string title)
        {
            return null;
        }
    }
}
