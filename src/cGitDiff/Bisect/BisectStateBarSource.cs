using cGitDiff.Core.Bisect;
using cGitDiff.Platform;
using cGitDiff.RichText;
using cGitDiff.Shell;
using Wpf.Ui.Controls;

namespace cGitDiff.Bisect;

/// <summary>The bar under the command bar while bisecting: what is being tested and the verdict buttons, or the result.</summary>
public sealed class BisectStateBarSource : IShellStateBarSource, IDisposable
{
    public const string BarId = "bisect";

    private const int BisectOrder = -10;
    private const string GoodLabel = "Good";
    private const string BadLabel = "Bad";
    private const string SkipLabel = "Skip";
    private const string EndLabel = "End bisect";
    private const string ShowLabel = "Show commit";
    private const string GoodTip = "The commit under test works";
    private const string BadTip = "The commit under test shows the bug";
    private const string SkipTip = "This commit cannot be tested, so leave it out";
    private const string EndTip = "Go back to where the bisect started";

    private readonly BisectSession session;
    private readonly BisectController controller;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly TimeProvider time;
    private IReadOnlyList<ShellStateBarEntry> entries = [];

    public BisectStateBarSource(BisectSession session, BisectController controller, IPlatformUiDispatcher dispatcher, TimeProvider time)
    {
        this.session = session;
        this.controller = controller;
        this.dispatcher = dispatcher;
        this.time = time;
        session.Changed += OnSessionChanged;
        entries = Build(session.State);
    }

    public event EventHandler? Changed;

    public IReadOnlyList<ShellStateBarEntry> Entries => entries;

    public void Dispose()
    {
        session.Changed -= OnSessionChanged;
    }

    /// <summary>The bars for a state; public so the texts can be tested without a window.</summary>
    public IReadOnlyList<ShellStateBarEntry> Build(BisectState? state)
    {
        if (state is null)
        {
            return [];
        }

        return [state.Phase switch
        {
            BisectPhase.Testing => Entry(ShellStateBarSeverity.Warning, BisectText.StateBarTesting(state), TestingActions()),
            BisectPhase.FirstBadFound => Entry(ShellStateBarSeverity.Informational, BisectText.StateBarFirstBad(state, time.GetUtcNow()), FinishedActions()),
            _ => Entry(ShellStateBarSeverity.Warning, BisectText.StateBarSkippedOnly(state), FinishedActions()),
        }];
    }

    private static ShellStateBarEntry Entry(ShellStateBarSeverity severity, RichTextLine text, IReadOnlyList<ShellStateBarAction> actions)
    {
        return new ShellStateBarEntry(BarId, severity, text, actions) { Order = BisectOrder, PathIcon = ShellPathIcon.Bisect };
    }

    private IReadOnlyList<ShellStateBarAction> TestingActions()
    {
        return
        [
            new ShellStateBarAction(GoodLabel, controller.GoodCommand) { ToolTip = GoodTip, Icon = SymbolRegular.Checkmark24 },
            new ShellStateBarAction(BadLabel, controller.BadCommand) { ToolTip = BadTip, Icon = SymbolRegular.Dismiss24 },
            new ShellStateBarAction(SkipLabel, controller.SkipCommand) { ToolTip = SkipTip, Appearance = ShellStateBarActionAppearance.Subtle },
            new ShellStateBarAction(EndLabel, controller.EndCommand) { ToolTip = EndTip, Appearance = ShellStateBarActionAppearance.Subtle },
        ];
    }

    private IReadOnlyList<ShellStateBarAction> FinishedActions()
    {
        return
        [
            new ShellStateBarAction(ShowLabel, controller.ShowCommand),
            new ShellStateBarAction(EndLabel, controller.EndCommand) { ToolTip = EndTip, IsAccent = true },
        ];
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(() =>
        {
            entries = Build(session.State);
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }
}
