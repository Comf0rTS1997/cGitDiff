namespace cGitDiff.Changes;

/// <summary>Lets the palette commands reach the commit box of the Changes page while it is open in this window.</summary>
public sealed class ChangesCommandHub
{
    private ChangesCommitViewModel? active;

    public event EventHandler? Changed;

    public ChangesCommitViewModel? Active => active;

    public void Attach(ChangesCommitViewModel commit)
    {
        Detach();
        active = commit;
        commit.PropertyChanged += OnCommitChanged;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Detach()
    {
        if (active is null)
        {
            return;
        }

        active.PropertyChanged -= OnCommitChanged;
        active = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnCommitChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
