using System.IO;
using System.Text;
using System.Windows;
using cGitDiff.AppModes;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace cGitDiff.Shell;

/// <summary>Runs as git's GIT_ASKPASS and SSH_ASKPASS: asks the user in a native dialog and prints the answer; the answer is never stored or logged.</summary>
public sealed class ShellAskPassMode : IAppModeHandler
{
    public const int CancelledExitCode = 1;

    private const string LayoutUri = "pack://application:,,,/cGitDiff;component/Resources/Layout.xaml";
    private const string StylesUri = "pack://application:,,,/cGitDiff;component/Resources/Styles.xaml";
    private const string AnswerTerminator = "\n";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<string, bool, string?> ask;

    public ShellAskPassMode()
        : this(ShowDialog)
    {
    }

    /// <summary>Lets a test answer without a window.</summary>
    internal ShellAskPassMode(Func<string, bool, string?> ask)
    {
        this.ask = ask;
    }

    public string Switch => "--askpass";

    public int Run(IReadOnlyList<string> arguments)
    {
        using var output = Console.OpenStandardOutput();
        return Run(arguments, output);
    }

    internal int Run(IReadOnlyList<string> arguments, Stream output)
    {
        var prompt = string.Join(' ', arguments);
        var answer = ask(prompt, ShellAskPassPrompt.IsSecret(prompt));
        if (answer is null)
        {
            return CancelledExitCode;
        }

        var bytes = Utf8.GetBytes(answer + AnswerTerminator);
        output.Write(bytes, 0, bytes.Length);
        output.Flush();
        return 0;
    }

    private static string? ShowDialog(string prompt, bool isSecret)
    {
        EnsureApplication();
        var window = new ShellAskPassWindow();
        window.Configure(prompt, isSecret);
        return window.ShowDialog() == true ? window.Answer : null;
    }

    // This process starts before the app, so it has no application object and so no theme and no layout resources.
    private static void EnsureApplication()
    {
        if (Application.Current is not null)
        {
            return;
        }

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
        application.Resources.MergedDictionaries.Add(new ControlsDictionary());
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(LayoutUri, UriKind.Absolute) });
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(StylesUri, UriKind.Absolute) });
        ApplicationThemeManager.ApplySystemTheme();
    }
}
