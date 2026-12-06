namespace cGitDiff.Palette;

/// <summary>What the palette lists first when it opens.</summary>
public enum PaletteMode
{
    GoTo,
    Commands,
}

/// <summary>Lets any part of a window open its palette without knowing the palette view model.</summary>
public interface IPaletteLauncher
{
    /// <summary>Raised when something asked for the palette; the palette view model of the window answers it.</summary>
    event EventHandler<PaletteMode>? OpenRequested;

    void Open(PaletteMode mode);
}

/// <summary>One per window; the command bar search box and the palette commands raise it and the palette view model listens.</summary>
public sealed class PaletteLauncher : IPaletteLauncher
{
    public event EventHandler<PaletteMode>? OpenRequested;

    public void Open(PaletteMode mode)
    {
        OpenRequested?.Invoke(this, mode);
    }
}
