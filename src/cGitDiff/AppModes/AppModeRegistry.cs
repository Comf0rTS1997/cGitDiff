using cGitDiff.Rebase;
using cGitDiff.Shell;

namespace cGitDiff.AppModes;

/// <summary>Finds the mode handler for the command line before any WPF startup.</summary>
public sealed class AppModeRegistry
{
    /// <summary>Set in the environment of git's child processes, because git passes only the prompt to GIT_ASKPASS and no switch.</summary>
    public const string ModeVariable = "CGITDIFF_MODE";

    private const string SwitchPrefix = "--";

    private readonly IReadOnlyList<IAppModeHandler> handlers;

    public AppModeRegistry(IReadOnlyList<IAppModeHandler> handlers)
    {
        this.handlers = handlers;
    }

    /// <summary>Every mode the app knows; an owner replaces a placeholder class and keeps its parameterless constructor.</summary>
    public static AppModeRegistry CreateDefault()
    {
        return new AppModeRegistry([new ShellAskPassMode(), new RebaseSequenceEditorMode(), new RebaseMessageEditorMode()]);
    }

    /// <summary>True when the command line selected a mode, whose result is then the exit code.</summary>
    public bool TryRun(IReadOnlyList<string> arguments, string? environmentMode, out int exitCode)
    {
        exitCode = 0;
        var handler = arguments.Count > 0 ? Find(arguments[0]) : null;
        if (handler is not null)
        {
            exitCode = handler.Run(arguments.Skip(1).ToList());
            return true;
        }

        handler = string.IsNullOrEmpty(environmentMode) ? null : Find(SwitchPrefix + environmentMode);
        if (handler is null)
        {
            return false;
        }

        exitCode = handler.Run(arguments);
        return true;
    }

    private IAppModeHandler? Find(string switchText)
    {
        return handlers.FirstOrDefault(candidate => string.Equals(candidate.Switch, switchText, StringComparison.OrdinalIgnoreCase));
    }
}
