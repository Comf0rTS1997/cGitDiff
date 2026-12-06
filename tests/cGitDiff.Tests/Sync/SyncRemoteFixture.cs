using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

/// <summary>A repository with one commit, its bare origin, and a helper that lets a teammate push ahead of it.</summary>
public abstract class SyncRemoteFixture : IDisposable
{
    protected SyncRemoteFixture()
    {
        Ops = OpsTestServices.Create();
        Origin = TempRepo.InitBare();
        Repo = TempRepo.Init();
        Repo.CommitFile("a.txt", "one\n", "first");
        Repo.AddRemote("origin", Origin);
        Repo.Git("push", "-u", "origin", "main");
    }

    protected OpsTestServices Ops { get; }

    protected TempRepo Origin { get; }

    protected TempRepo Repo { get; }

    public void Dispose()
    {
        Repo.Dispose();
        Origin.Dispose();
    }

    /// <summary>A teammate clones the origin, commits and pushes; returns their commit.</summary>
    protected GitObjectId TeammatePushes(string file)
    {
        using TempRepo other = TempRepo.CloneOf(Origin);
        GitObjectId theirs = other.CommitFile(file, "theirs\n", $"teammate adds {file}");
        other.Git("push", "origin", "main");
        return theirs;
    }
}
