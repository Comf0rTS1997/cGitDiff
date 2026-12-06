using cGitDiff.AppModes;
using cGitDiff.Rebase;
using cGitDiff.Shell;

namespace cGitDiff.Tests.App;

public sealed class AppModeTests
{
    [Fact]
    public void TheDefaultRegistry_KnowsTheEditorModes_AndTheyFailWhenGitPassesNoFile()
    {
        var registry = AppModeRegistry.CreateDefault();

        // The askpass mode shows a window, so it is covered by the shell tests with an injected dialog.
        foreach (var mode in new[] { "--sequence-editor", "--editor" })
        {
            Assert.True(registry.TryRun([mode, "arg"], null, out var exitCode), mode);
            Assert.NotEqual(0, exitCode);
        }
    }

    [Fact]
    public void AFirstArgumentThatIsNoMode_StartsTheApp()
    {
        var registry = AppModeRegistry.CreateDefault();

        Assert.False(registry.TryRun([@"C:\repos\app"], null, out _));
        Assert.False(registry.TryRun([], null, out _));
    }

    [Fact]
    public void TheModeSwitch_ReceivesTheArgumentsAfterIt()
    {
        var handler = new RecordingMode("--askpass");
        var registry = new AppModeRegistry([handler]);

        Assert.True(registry.TryRun(["--askpass", "Password for 'https://x':"], null, out var exitCode));

        Assert.Equal(["Password for 'https://x':"], handler.Received);
        Assert.Equal(42, exitCode);
    }

    [Fact]
    public void TheEnvironmentMode_RunsAskpassWhenGitGivesOnlyThePrompt()
    {
        var handler = new RecordingMode("--askpass");
        var registry = new AppModeRegistry([handler]);

        Assert.True(registry.TryRun(["Username for 'https://x':"], "askpass", out _));

        Assert.Equal(["Username for 'https://x':"], handler.Received);
    }

    [Fact]
    public void AnExplicitSwitch_WinsOverTheEnvironmentMode()
    {
        var askpass = new RecordingMode("--askpass");
        var editor = new RecordingMode("--editor");
        var registry = new AppModeRegistry([askpass, editor]);

        Assert.True(registry.TryRun(["--editor", "msg.txt"], "askpass", out _));

        Assert.Equal(["msg.txt"], editor.Received);
        Assert.Empty(askpass.Received);
    }

    [Fact]
    public void AnUnknownEnvironmentMode_IsIgnored()
    {
        Assert.False(new AppModeRegistry([new RecordingMode("--askpass")]).TryRun([@"C:\repos"], "nonsense", out _));
    }

    [Fact]
    public void TheGate_StartsNormal_AndSaysWhyItIsDisabledInBisect()
    {
        var gate = new AppModeGate();
        var raised = new List<string?>();
        gate.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var modeChanged = 0;
        gate.ModeChanged += (_, _) => modeChanged++;

        Assert.True(gate.IsNormal);
        Assert.Null(gate.DisabledReason);

        gate.SetMode(AppMode.Bisect);
        gate.SetMode(AppMode.Bisect);

        Assert.False(gate.IsNormal);
        Assert.Equal("Not available in bisect mode", gate.DisabledReason);
        Assert.Equal(1, modeChanged);
        Assert.Contains(nameof(IAppModeGate.IsNormal), raised);

        gate.SetMode(AppMode.Normal);
        Assert.True(gate.IsNormal);
        Assert.Null(gate.DisabledReason);
    }

    private sealed class RecordingMode : IAppModeHandler
    {
        public RecordingMode(string switchText)
        {
            Switch = switchText;
        }

        public string Switch { get; }

        public List<string> Received { get; } = [];

        public int Run(IReadOnlyList<string> arguments)
        {
            Received.AddRange(arguments);
            return 42;
        }
    }
}