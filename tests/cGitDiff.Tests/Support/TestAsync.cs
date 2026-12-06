namespace cGitDiff.Tests.Support;

/// <summary>The one place test setup blocks on async work; tests run on pool threads with no UI context, so it cannot deadlock.</summary>
public static class TestAsync
{
    public static T Run<T>(Task<T> task)
    {
        return task.GetAwaiter().GetResult();
    }

    public static void Run(Task task)
    {
        task.GetAwaiter().GetResult();
    }
}
