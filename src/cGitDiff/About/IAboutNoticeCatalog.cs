namespace cGitDiff.About;

/// <summary>Reads the license texts that the build embedded in the assembly.</summary>
public interface IAboutNoticeCatalog
{
    /// <summary>The license of cGitDiff itself.</summary>
    AboutNotice LoadApplication();

    /// <summary>The software shipped with cGitDiff, in the order the build listed it.</summary>
    IReadOnlyList<AboutNotice> LoadShipped();
}
