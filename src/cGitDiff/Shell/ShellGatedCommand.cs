using System.Windows.Input;
using cGitDiff.AppModes;

namespace cGitDiff.Shell;

/// <summary>Wraps a command bound to a shortcut so it is inert in bisect mode unless the command is bisect-safe, and while typing when it must not steal keys.</summary>
public sealed class ShellGatedCommand : ICommand
{
    private readonly ICommand inner;
    private readonly IAppModeGate gate;
    private readonly bool isBisectSafe;
    private readonly bool isSuppressedInTextInput;

    public ShellGatedCommand(ICommand inner, IAppModeGate gate, bool isBisectSafe, bool isSuppressedInTextInput)
    {
        this.inner = inner;
        this.gate = gate;
        this.isBisectSafe = isBisectSafe;
        this.isSuppressedInTextInput = isSuppressedInTextInput;
        inner.CanExecuteChanged += (_, _) => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        gate.ModeChanged += (_, _) => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
        if (isSuppressedInTextInput && ShellTextInputFocus.IsTextInputFocused())
        {
            return false;
        }

        return (isBisectSafe || gate.IsNormal) && inner.CanExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            inner.Execute(parameter);
        }
    }
}
