using System.Text.RegularExpressions;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryConventionTests
{
    private const string WpfUiListRowBase = "BasedOn=\"{StaticResource {x:Type ListBoxItem}}\"";
    private const string GlobalViewPrefix = "HistoryGlobal";

    [GeneratedRegex(@"\bcatch\b[^{;]*\{(?:\s|//[^\r\n]*)*\}")]
    private static partial Regex CatchWithoutCode();

    [GeneratedRegex(@"(DividerStrokeColor|SubtleFillColor|AccentFillColor|ControlFillColor|LayerFillColor|CardBackgroundFill|SolidBackground|ControlStrokeColor|SystemAccentColor|TextFillColor|TextOnAccentFillColor|AccentTextFillColor)\w*Brush")]
    private static partial Regex WpfUiSubstituteBrush();

    [Fact]
    public void No_catch_block_in_the_history_code_is_empty_or_holds_only_comments()
    {
        List<string> found = [];

        foreach (string folder in new[] { SourceFolder("cGitDiff"), SourceFolder("cGitDiff.Core") })
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match match in CatchWithoutCode().Matches(File.ReadAllText(file)))
                {
                    found.Add($"{Path.GetFileName(file)}: {match.Value.ReplaceLineEndings(" ")}");
                }
            }
        }

        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void No_history_view_names_a_wpf_ui_substitute_brush_or_builds_on_the_wpf_ui_list_row()
    {
        List<string> found = [];

        foreach (string file in Directory.EnumerateFiles(SourceFolder("cGitDiff"), "*.xaml", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);

            if (name.StartsWith(GlobalViewPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            found.AddRange(WpfUiSubstituteBrush().Matches(text).Select(match => $"{name}: {match.Value}"));

            if (text.Contains(WpfUiListRowBase, StringComparison.Ordinal))
            {
                found.Add($"{name}: {WpfUiListRowBase}");
            }
        }

        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void The_scan_recognises_empty_and_comment_only_catch_blocks()
    {
        Assert.Matches(CatchWithoutCode(), "try { } catch (IOException) { }");
        Assert.Matches(CatchWithoutCode(), "catch (ObjectDisposedException)\n{\n    // Already stopped.\n}");
        Assert.Matches(CatchWithoutCode(), "catch (Exception ex) when (ex is IOException)\r\n{\r\n}");
        Assert.DoesNotMatch(CatchWithoutCode(), "catch (GitError)\n{\n    // Reported by the caller.\n    return false;\n}");
    }

    private static string SourceFolder(string project)
    {
        string? folder = AppContext.BaseDirectory;

        while (folder is not null)
        {
            string candidate = Path.Combine(folder, "src", project, "History");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            folder = Path.GetDirectoryName(folder);
        }

        throw new DirectoryNotFoundException($"The History source folder of {project} was not found above the test output.");
    }
}
