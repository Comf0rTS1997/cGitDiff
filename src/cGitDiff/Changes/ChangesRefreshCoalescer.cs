namespace cGitDiff.Changes;

/// <summary>Runs one refresh at a time and remembers at most one more request made meanwhile, so a burst of file changes costs two status runs at most.</summary>
public sealed class ChangesRefreshCoalescer
{
    private readonly Func<CancellationToken, Task> refresh;
    private readonly object gate = new();
    private bool running;
    private bool queued;

    public ChangesRefreshCoalescer(Func<CancellationToken, Task> refresh)
    {
        this.refresh = refresh;
    }

    /// <summary>Runs a refresh; while one runs, a request returns at once and the running refresh then runs once more.</summary>
    public async Task RequestAsync(CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (running)
            {
                queued = true;
                return;
            }

            running = true;
        }

        try
        {
            do
            {
                lock (gate)
                {
                    queued = false;
                }

                await refresh(cancellationToken).ConfigureAwait(true);
            }
            while (TakeQueued() && !cancellationToken.IsCancellationRequested);
        }
        finally
        {
            lock (gate)
            {
                running = false;
                queued = false;
            }
        }
    }

    private bool TakeQueued()
    {
        lock (gate)
        {
            return queued;
        }
    }
}
