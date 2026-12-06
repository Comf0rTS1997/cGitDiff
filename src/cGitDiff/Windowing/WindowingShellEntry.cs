using cGitDiff.Dialogs;
using cGitDiff.Shell;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>An open shell window with the pieces of its scope that the window service needs.</summary>
public sealed record WindowingShellEntry(ShellWindow Window, ShellViewModel ViewModel, IWorkspace Workspace, IDialogService Dialogs);
