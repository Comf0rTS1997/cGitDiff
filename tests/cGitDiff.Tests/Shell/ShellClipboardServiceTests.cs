using System.Runtime.InteropServices;
using cGitDiff.Platform;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Shell;

public sealed class ShellClipboardServiceTests
{
    private readonly FakeToastService toasts = new();

    [Fact]
    public void TheTextGoesToTheClipboard()
    {
        var written = new List<string>();
        var clipboard = new PlatformClipboardService(toasts, written.Add);

        clipboard.SetText("a1b2c3d");

        Assert.Equal(["a1b2c3d"], written);
        Assert.Empty(toasts.Toasts);
    }

    [Fact]
    public void AClipboardAnotherProgramHolds_ToastsInsteadOfThrowing()
    {
        var clipboard = new PlatformClipboardService(toasts, _ => throw new COMException("CLIPBRD_E_CANT_OPEN", unchecked((int)0x800401D0)));

        clipboard.SetText("a1b2c3d");

        var toast = Assert.Single(toasts.Toasts);
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains("clipboard", toast.Text);
    }

    [Fact]
    public void AnythingElseThatGoesWrong_IsNotHidden()
    {
        var clipboard = new PlatformClipboardService(toasts, _ => throw new InvalidOperationException("not the clipboard"));

        Assert.Throws<InvalidOperationException>(() => clipboard.SetText("x"));
    }
}
