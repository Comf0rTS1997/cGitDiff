using System.Diagnostics;
using System.Text;

namespace cGitDiff.Core.Git;

/// <summary>Builds the ProcessStartInfo for a git request, including the base environment every call gets.</summary>
internal static class GitStartInfoBuilder
{
    private const string ConfigOption = "-c";
    private const string NoShowSignatureConfig = "log.showSignature=false";
    private const string TerminalPrompt = "GIT_TERMINAL_PROMPT";
    private const string OptionalLocks = "GIT_OPTIONAL_LOCKS";
    private const string AskPass = "GIT_ASKPASS";
    private const string SshAskPass = "SSH_ASKPASS";
    private const string SshAskPassRequire = "SSH_ASKPASS_REQUIRE";
    private const string SshAskPassForce = "force";
    private const string CredentialManagerInteractive = "GCM_INTERACTIVE";
    private const string CredentialManagerNever = "never";
    private const string LocaleAll = "LC_ALL";
    private const string Language = "LANG";
    private const string StableLocale = "C";
    private const string Disabled = "0";

    private static readonly string[] InheritedRepositoryVariables =
    [
        "GIT_DIR",
        "GIT_WORK_TREE",
        "GIT_INDEX_FILE",
        "GIT_OBJECT_DIRECTORY",
        "GIT_COMMON_DIR",
        "GIT_PREFIX",
        "GIT_NAMESPACE",
    ];

    private static readonly UTF8Encoding Utf8 = new(false);

    public static ProcessStartInfo Build(GitEnvironment environment, GitRequest request)
    {
        var startInfo = new ProcessStartInfo(environment.GitPath)
        {
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };

        foreach (string arg in ArgumentsOf(request))
        {
            startInfo.ArgumentList.Add(arg);
        }

        ApplyEnvironment(startInfo.Environment, environment, request);
        return startInfo;
    }

    /// <summary>The exact arguments git is started with, which the command log shows too.</summary>
    public static IReadOnlyList<string> ArgumentsOf(GitRequest request)
    {
        // A user's log.showSignature prints signature text into log output the app parses, so every call turns it off.
        return [ConfigOption, NoShowSignatureConfig, .. request.Args];
    }

    private static void ApplyEnvironment(IDictionary<string, string?> target, GitEnvironment environment, GitRequest request)
    {
        foreach (string name in InheritedRepositoryVariables)
        {
            target.Remove(name);
        }

        target[TerminalPrompt] = Disabled;
        target[LocaleAll] = StableLocale;
        target[Language] = StableLocale;

        if (request.Access != GitAccess.Write)
        {
            target[OptionalLocks] = Disabled;
        }

        if (request.NonInteractive)
        {
            ApplyNonInteractive(target);
        }
        else if (environment.AskPassPath is { } askPass)
        {
            target[AskPass] = askPass;
            target[SshAskPass] = askPass;
            target[SshAskPassRequire] = SshAskPassForce;
        }

        foreach ((string name, string value) in environment.ExtraVariables)
        {
            target[name] = value;
        }

        ApplyOverrides(target, request.Environment);
    }

    private static void ApplyNonInteractive(IDictionary<string, string?> target)
    {
        target.Remove(AskPass);
        target.Remove(SshAskPass);
        target.Remove(SshAskPassRequire);
        target[CredentialManagerInteractive] = CredentialManagerNever;
    }

    private static void ApplyOverrides(IDictionary<string, string?> target, IReadOnlyDictionary<string, string?>? overrides)
    {
        if (overrides is null)
        {
            return;
        }

        foreach ((string name, string? value) in overrides)
        {
            if (value is null)
            {
                target.Remove(name);
                continue;
            }

            target[name] = value;
        }
    }
}
