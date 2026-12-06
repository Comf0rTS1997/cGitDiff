namespace cGitDiff.About;

/// <summary>One piece of software the About window credits: what it is, what it does here, where it lives and its full license text.</summary>
public sealed record AboutNotice(string Name, string Package, string Version, string Use, string Url, string License, string Text)
{
    public bool HasPackage => Package.Length > 0 && !string.Equals(Package, Name, StringComparison.OrdinalIgnoreCase);

    public bool HasText => Text.Length > 0;

    /// <summary>The address without its scheme, which is how a person reads it.</summary>
    public string UrlText => Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.Host + uri.AbsolutePath.TrimEnd('/') : Url;

    public string Subtitle => HasPackage ? $"{Use} · {Package}" : Use;
}
