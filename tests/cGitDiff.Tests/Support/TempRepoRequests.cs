namespace cGitDiff.Tests.Support;

/// <summary>Builds git requests that run inside a temp repo.</summary>
public static class TempRepoRequests
{
    public static GitRequest ReadRequestFor(this TempRepo repo, params string[] args)
    {
        return GitRequest.Read(repo.Path, args);
    }

    public static GitRequest WriteRequestFor(this TempRepo repo, params string[] args)
    {
        return GitRequest.Write(repo.Path, args);
    }
}
