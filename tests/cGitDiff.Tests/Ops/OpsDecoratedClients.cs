using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Ops;

/// <summary>Wraps every git call of a real client factory so a test can watch it, or fail it after git finished.</summary>
public sealed class OpsDecoratedClients : IGitClientFactory
{
    private readonly IGitClientFactory inner;
    private readonly Func<GitRequest, Func<Task<GitResult>>, Task<GitResult>> around;

    public OpsDecoratedClients(IGitClientFactory inner, Func<GitRequest, Func<Task<GitResult>>, Task<GitResult>> around)
    {
        this.inner = inner;
        this.around = around;
    }

    public IGitClient Unscoped => new Client(inner.Unscoped, around);

    public IGitClient For(RepoContext repo)
    {
        return new Client(inner.For(repo), around);
    }

    /// <summary>Records every request without changing what runs.</summary>
    public static OpsDecoratedClients Recording(IGitClientFactory inner, List<GitRequest> requests)
    {
        return new OpsDecoratedClients(
            inner,
            async (request, run) =>
            {
                lock (requests)
                {
                    requests.Add(request);
                }

                return await run();
            });
    }

    private sealed class Client : IGitClient
    {
        private readonly IGitClient inner;
        private readonly Func<GitRequest, Func<Task<GitResult>>, Task<GitResult>> around;

        public Client(IGitClient inner, Func<GitRequest, Func<Task<GitResult>>, Task<GitResult>> around)
        {
            this.inner = inner;
            this.around = around;
        }

        public Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
        {
            return around(request, () => inner.RunAsync(request, cancellationToken));
        }

        public IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, CancellationToken cancellationToken)
        {
            return inner.StreamAsync(request, cancellationToken);
        }
    }
}
