namespace cGitDiff.Tests.Support;

/// <summary>The isolated git setup every test process shares: no system config, a private global config, no prompts.</summary>
public static class GitTestEnvironment
{
    private const string ConfigLineEnding = "\n";

    private const string ConfigText = """
        [user]
        	name = Test User
        	email = test@example.com
        [commit]
        	gpgsign = false
        [tag]
        	gpgsign = false
        [init]
        	defaultBranch = main
        [core]
        	autocrlf = false
        	longpaths = true
        	fsmonitor = false
        [gc]
        	auto = 0
        [maintenance]
        	auto = false
        [pull]
        	rebase = false
        [protocol "file"]
        	allow = always
        [advice]
        	detachedHead = false
        """;

    private static readonly Lazy<IReadOnlyDictionary<string, string>> variables = new(Build);

    public static IReadOnlyDictionary<string, string> Variables => variables.Value;

    public static string GlobalConfigPath => Variables["GIT_CONFIG_GLOBAL"];

    public static void Apply(GitEnvironment environment)
    {
        foreach ((string name, string value) in Variables)
        {
            environment.SetVariable(name, value);
        }
    }

    private static IReadOnlyDictionary<string, string> Build()
    {
        string directory = Path.Combine(TempDirectory.BasePath, $"config-{Environment.ProcessId}");
        Directory.CreateDirectory(directory);
        string globalConfig = Path.Combine(directory, "gitconfig");
        File.WriteAllText(globalConfig, ConfigText.ReplaceLineEndings(ConfigLineEnding));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TempDirectory.TryDelete(directory);

        return new Dictionary<string, string>
        {
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            ["GIT_CONFIG_GLOBAL"] = globalConfig,
            ["GIT_TERMINAL_PROMPT"] = "0",
            ["GIT_ATTR_NOSYSTEM"] = "1",
            ["HOME"] = directory,
            ["USERPROFILE"] = directory,
        };
    }
}
