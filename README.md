<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
    <img alt="cGitDiff — A fast, native Git GUI for Windows 11." src="docs/images/banner-light.png" width="100%">
  </picture>
</h1>

A fast, native Git GUI for Windows 11, built with WPF and .NET 10.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/screenshot-dark.png">
    <img alt="cGitDiff history in the Global view: the whole repository graph with branches, merges, tags and a stash." src="docs/images/screenshot-light.png" width="100%">
  </picture>
</p>

- Streaming history graph that stays responsive on repositories with tens of thousands of commits.
- Staging, hunk and line-level patches, diff, blame, bisect and conflict resolution.
- Talks to the installed `git.exe`; no bundled Git library.

## Build

```
dotnet build cGitDiff.slnx -c Release
dotnet test cGitDiff.slnx -c Release --filter "Category!=Perf"
```

Performance tests (`Category=Perf`) generate a 50,000-commit repository once under `%TEMP%\cgitdiff-perf`.

## License

MIT. See [LICENSE](LICENSE).
