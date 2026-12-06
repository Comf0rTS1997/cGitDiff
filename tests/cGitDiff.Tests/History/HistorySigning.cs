using System.Diagnostics;

namespace cGitDiff.Tests.History;

/// <summary>Sets up SSH commit signing in a temp repository, so tests can make commits git reports as signed.</summary>
public static class HistorySigning
{
    public static void Configure(TempRepo repo)
    {
        string key = Path.Combine(repo.Root, "signing-key");
        var start = new ProcessStartInfo(FindSshKeygen()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };

        foreach (string arg in new[] { "-t", "ed25519", "-N", string.Empty, "-q", "-f", key })
        {
            start.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("ssh-keygen did not start.");
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);

        string allowed = Path.Combine(repo.Root, "allowed-signers");
        File.WriteAllText(allowed, "test@example.com " + File.ReadAllText(key + ".pub"));
        repo.Git("config", "gpg.format", "ssh");
        repo.Git("config", "user.signingkey", key + ".pub");
        repo.Git("config", "gpg.ssh.allowedSignersFile", allowed);
    }

    public static GitObjectId CommitSigned(TempRepo repo, string file, string message)
    {
        repo.Write(file, message);
        repo.Git("add", "-A");
        repo.Git("commit", "-S", "-m", message);
        return repo.Head;
    }

    private static string FindSshKeygen()
    {
        string gitPath = GitTestContext.Shared.GitEnv.GitPath;
        string? folder = Path.GetDirectoryName(gitPath);

        while (folder is not null)
        {
            string candidate = Path.Combine(folder, "usr", "bin", "ssh-keygen.exe");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            folder = Path.GetDirectoryName(folder);
        }

        throw new InvalidOperationException($"ssh-keygen was not found next to {gitPath}.");
    }
}
