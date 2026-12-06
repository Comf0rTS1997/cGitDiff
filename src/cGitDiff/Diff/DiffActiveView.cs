namespace cGitDiff.Diff;

/// <summary>Remembers which diff view the user touched last in a window, so F7 and the diff palette commands act on that one.</summary>
public sealed class DiffActiveView
{
    public DiffViewModel? Current { get; private set; }

    public void Activate(DiffViewModel viewModel)
    {
        Current = viewModel;
    }

    public void Deactivate(DiffViewModel viewModel)
    {
        if (ReferenceEquals(Current, viewModel))
        {
            Current = null;
        }
    }
}
