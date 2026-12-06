namespace cGitDiff.Core.Diff;

/// <summary>Builds the argument lists of the `git diff` calls so every call prints the same stable, machine-readable format.</summary>
internal static class DiffArguments
{
    /// <summary>One huge -U value shows the whole file without a separate mode that older git lacks.</summary>
    private const int FullFileContextArgument = 100_000_000;

    private static readonly string[] StableFlags =
    [
        "-c",
        "core.quotePath=false",
        "diff",
        "--no-color",
        "--no-ext-diff",
        "--no-textconv",
        "--submodule=short",
        "--src-prefix=a/",
        "--dst-prefix=b/",
        "-M",
    ];

    public static string[] ForChangeList(IReadOnlyList<string> targetArguments)
    {
        List<string> args = [.. StableFlags];
        args.Add("--raw");
        args.Add("--numstat");
        args.Add("-z");
        args.Add("--no-abbrev");
        args.AddRange(targetArguments);
        args.Add("--");
        return args.ToArray();
    }

    public static string[] ForFileDiff(IReadOnlyList<string> targetArguments, DiffOptions options, IReadOnlyList<string> paths)
    {
        List<string> args = FileDiffPrefix(options);
        args.AddRange(targetArguments);
        args.Add("--");
        args.AddRange(paths);
        return args.ToArray();
    }

    /// <summary>The diff of an untracked file against nothing, which `diff --no-index` prints in the same shape as a tracked new file.</summary>
    public static string[] ForUntrackedFile(DiffOptions options, string path)
    {
        List<string> args = FileDiffPrefix(options);
        args.Add("--no-index");
        args.Add("--");
        args.Add("/dev/null");
        args.Add(path);
        return args.ToArray();
    }

    private static List<string> FileDiffPrefix(DiffOptions options)
    {
        List<string> args = [.. StableFlags];
        int context = options.ContextLines == DiffOptions.FullFileContext ? FullFileContextArgument : options.ContextLines;
        args.Add($"-U{context}");

        switch (options.Whitespace)
        {
            case DiffWhitespaceMode.IgnoreAll:
                args.Add("-w");
                break;
            case DiffWhitespaceMode.IgnoreChanges:
                args.Add("-b");
                break;
        }

        return args;
    }
}
