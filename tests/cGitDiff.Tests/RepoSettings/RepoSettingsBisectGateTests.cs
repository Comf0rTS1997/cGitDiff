using System.ComponentModel;
using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Lfs;
using cGitDiff.RepoSettings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Lfs;

namespace cGitDiff.Tests.RepoSettings;

/// <summary>An open settings window follows the bisect gate while it stays open: every write action is off with the reason, and on again afterwards.</summary>
public sealed class RepoSettingsBisectGateTests : IDisposable
{
    private const string Reason = "Not available in bisect mode";

    private readonly RepoSettingsTestKit kit = new();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public RepoSettingsBisectGateTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("push", "origin", "main:release");
        repo.Git("fetch", "origin");
        repo.Branch("feature");
    }

    public void Dispose()
    {
        kit.Dispose();
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task The_branches_section_stops_changing_upstreams_while_bisecting_and_resumes_after()
    {
        RepoContext context = await kit.OpenAsync(repo);
        using var section = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await section.LoadAsync(context, CancellationToken.None);
        RepoSettingsBranchRow feature = section.Rows.Single(row => row.Name == "feature");
        var notified = new List<string?>();
        section.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        Assert.True(section.IsWritable);
        Assert.Null(section.DisabledReason);
        Assert.True(section.ApplyUpstreamCommand.CanExecute(feature));

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.False(section.IsWritable);
        Assert.Equal(Reason, section.DisabledReason);
        Assert.Contains(nameof(RepoSettingsBranchesViewModel.IsWritable), notified);
        Assert.Contains(nameof(RepoSettingsBranchesViewModel.DisabledReason), notified);
        Assert.False(section.ApplyUpstreamCommand.CanExecute(feature));
        feature.SelectedUpstream = "origin/release";
        Assert.Equal(string.Empty, repo.TryGit("config", "branch.feature.merge").StdoutText.Trim());

        kit.Gate.SetMode(AppMode.Normal);

        Assert.True(section.IsWritable);
        Assert.Null(section.DisabledReason);
        Assert.True(section.ApplyUpstreamCommand.CanExecute(feature));
    }

    [Fact]
    public async Task The_default_branch_box_stops_writing_while_bisecting_and_resumes_after()
    {
        repo.Branch("develop");
        RepoContext context = await kit.OpenAsync(repo);
        using var section = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        await section.LoadAsync(context, CancellationToken.None);
        RepoSettingsDefaultBranchOption develop = section.DefaultBranchOptions.Single(option => option.Value == "develop");
        Assert.True(section.SetDefaultBranchCommand.CanExecute(develop));

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.False(section.SetDefaultBranchCommand.CanExecute(develop));
        section.SelectedDefaultBranch = develop;
        Assert.Equal(string.Empty, repo.TryGit("config", "--local", "cgitdiff.defaultBranch").StdoutText.Trim());

        kit.Gate.SetMode(AppMode.Normal);

        Assert.True(section.SetDefaultBranchCommand.CanExecute(develop));
    }

    [Fact]
    public async Task The_remotes_section_switches_every_write_command_off_and_back_on()
    {
        RepoContext context = await kit.OpenAsync(repo);
        using var section = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        await section.LoadAsync(context, CancellationToken.None);
        RepoSettingsRemoteRow row = Assert.Single(section.Rows);
        ICommand[] writes = [section.AddCommand, section.EditUrlCommand, section.RenameCommand, section.PruneCommand, section.RemoveCommand];
        Assert.All(writes, command => Assert.True(command.CanExecute(command == section.AddCommand ? null : row)));
        int raised = 0;
        foreach (ICommand command in writes)
        {
            command.CanExecuteChanged += (_, _) => raised++;
        }

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.Equal(writes.Length, raised);
        Assert.Equal(Reason, section.DisabledReason);
        Assert.All(writes, command => Assert.False(command.CanExecute(command == section.AddCommand ? null : row)));

        kit.Gate.SetMode(AppMode.Normal);

        Assert.All(writes, command => Assert.True(command.CanExecute(command == section.AddCommand ? null : row)));
        Assert.Equal(writes.Length * 2, raised);
    }

    [Fact]
    public async Task The_identity_section_cannot_save_or_reset_while_bisecting_even_with_changes_typed()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await kit.Config.SetIdentityAsync(context, "Local Person", "local@example.com", CancellationToken.None);
        using var section = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
        await section.LoadAsync(context, CancellationToken.None);
        section.Name = "Someone Else";
        Assert.True(section.SaveCommand.CanExecute(null));
        Assert.True(section.UseGlobalCommand.CanExecute(null));

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.False(section.IsWritable);
        Assert.False(section.SaveCommand.CanExecute(null));
        Assert.False(section.UseGlobalCommand.CanExecute(null));
        Assert.Equal(Reason, section.DisabledReason);

        kit.Gate.SetMode(AppMode.Normal);

        Assert.True(section.SaveCommand.CanExecute(null));
        Assert.True(section.UseGlobalCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_lfs_section_keeps_refreshing_locks_but_cannot_track_untrack_or_unlock_while_bisecting()
    {
        var lfs = new FakeLfsService();
        var pattern = new LfsPattern("*.psd", ".gitattributes", false);
        lfs.Patterns.Add(pattern);
        lfs.Locks.Add(new LfsLock("1", "a.psd", "me", true, null));
        kit.Workspace.Focus(FakeWorkspace.MakeRepo("gatelfs"));
        RepoContext context = kit.Workspace.Repo!;
        using var section = new RepoSettingsLfsViewModel(lfs, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        await section.LoadAsync(context, CancellationToken.None);
        RepoSettingsLockRow lockRow = Assert.Single(section.Locks);

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.False(section.TrackPatternCommand.CanExecute(null));
        Assert.False(section.UntrackCommand.CanExecute(pattern));
        Assert.False(section.ReleaseCommand.CanExecute(lockRow));
        Assert.False(lockRow.ActionCommand.CanExecute(lockRow));
        Assert.True(section.RefreshLocksCommand.CanExecute(null));
        Assert.Equal(Reason, section.DisabledReason);

        kit.Gate.SetMode(AppMode.Normal);

        Assert.True(section.TrackPatternCommand.CanExecute(null));
        Assert.True(section.UntrackCommand.CanExecute(pattern));
        Assert.True(lockRow.ActionCommand.CanExecute(lockRow));
    }

    [Fact]
    public void The_window_view_model_reports_the_reason_for_its_banner_and_stops_listening_when_disposed()
    {
        var branches = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        var remotes = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        var identity = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
        var lfs = new RepoSettingsLfsViewModel(new FakeLfsService(), new LfsActions(kit.Workspace, new FakeLfsService(), kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        var root = new RepoSettingsViewModel(branches, remotes, identity, lfs, kit.Gate);
        var notified = new List<string?>();
        root.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        Assert.False(root.HasDisabledReason);

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.True(root.HasDisabledReason);
        Assert.Equal(Reason, root.DisabledReason);
        Assert.Contains(nameof(RepoSettingsViewModel.DisabledReason), notified);
        Assert.All(root.Sections, section => Assert.False(section.IsWritable));

        root.Dispose();
        foreach (RepoSettingsSectionViewModel section in root.Sections)
        {
            section.Dispose();
        }

        notified.Clear();
        kit.Gate.SetMode(AppMode.Normal);

        Assert.Empty(notified);
    }

    [Fact]
    public void A_gate_that_does_not_change_raises_nothing()
    {
        using var section = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        var notified = new List<PropertyChangedEventArgs>();
        section.PropertyChanged += (_, e) => notified.Add(e);

        kit.Gate.SetMode(AppMode.Normal);

        Assert.Empty(notified);
    }
}
