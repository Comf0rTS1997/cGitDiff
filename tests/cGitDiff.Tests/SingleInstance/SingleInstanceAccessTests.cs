using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using cGitDiff.SingleInstance;

namespace cGitDiff.Tests.SingleInstance;

/// <summary>A running instance at another elevation is unreachable, which must mean "start on my own" and never a crash.</summary>
public sealed class SingleInstanceAccessTests
{
    [Fact]
    public void A_pipe_this_user_cannot_open_means_no_instance_answered()
    {
        string instance = $"cgitdiff-test-{Guid.NewGuid():N}";
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(Self(), PipeAccessRights.FullControl, AccessControlType.Deny));
        using NamedPipeServerStream locked = NamedPipeServerStreamAcl.Create(
            SingleInstanceCoordinator.PipeNameFor(instance), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
        using var coordinator = new SingleInstanceCoordinator(instance);

        bool forwarded = coordinator.TryForward(["C:\\repo"]);

        Assert.False(forwarded);
    }

    [Fact]
    public void A_mutex_this_user_cannot_open_means_this_process_is_not_primary_instead_of_crashing()
    {
        string instance = $"cgitdiff-test-{Guid.NewGuid():N}";
        var security = new MutexSecurity();
        security.AddAccessRule(new MutexAccessRule(Self(), MutexRights.FullControl, AccessControlType.Deny));
        using Mutex locked = MutexAcl.Create(false, $@"Local\{instance}.Primary", out bool created, security);
        Assert.True(created);
        using var coordinator = new SingleInstanceCoordinator(instance);

        bool primary = coordinator.TryBecomePrimary();

        Assert.False(primary);
    }

    [Fact]
    public void An_ordinary_free_instance_still_becomes_primary_and_a_second_one_does_not()
    {
        string instance = $"cgitdiff-test-{Guid.NewGuid():N}";
        using var first = new SingleInstanceCoordinator(instance);
        using var second = new SingleInstanceCoordinator(instance);

        Assert.True(first.TryBecomePrimary());
        Assert.False(second.TryBecomePrimary());
    }

    private static SecurityIdentifier Self()
    {
        return WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current user has no SID.");
    }
}
