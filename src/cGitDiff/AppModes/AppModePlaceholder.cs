namespace cGitDiff.AppModes;

/// <summary>Shared behavior of the placeholder modes: report that the owner has not built the mode yet and fail.</summary>
public abstract class AppModePlaceholder : IAppModeHandler
{
    private const int NotImplementedExitCode = 2;
    private const string NotImplementedMessage = "not implemented yet";

    public abstract string Switch { get; }

    public int Run(IReadOnlyList<string> arguments)
    {
        Console.Error.WriteLine($"{Switch}: {NotImplementedMessage}");
        return NotImplementedExitCode;
    }
}
