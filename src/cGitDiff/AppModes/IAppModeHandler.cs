namespace cGitDiff.AppModes;

/// <summary>A command-line mode that runs instead of the app, such as the askpass or editor helpers git launches.</summary>
public interface IAppModeHandler
{
    /// <summary>The reserved first argument that selects this mode, for example "--askpass".</summary>
    string Switch { get; }

    /// <summary>Runs the mode with the arguments after the switch and returns the process exit code.</summary>
    int Run(IReadOnlyList<string> arguments);
}
