using cGitDiff.Core.Rebase;

namespace cGitDiff.Tests.Rebase;

/// <summary>Stands in for the app's editor modes, which tests must not launch: a PowerShell script that speaks the same pipe protocol as the real client.</summary>
public sealed class RebaseTestEditor : IDisposable
{
    private const string ScriptName = "editor.ps1";
    private const string PowerShellRelativePath = @"System32\WindowsPowerShell\v1.0\powershell.exe";

    private const string Script = """
        param([string]$Kind, [string]$File)
        $ErrorActionPreference = 'Stop'
        $utf8 = New-Object System.Text.UTF8Encoding($false)
        $full = [System.IO.Path]::GetFullPath($File)
        $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', $env:CGITDIFF_EDITOR_PIPE, [System.IO.Pipes.PipeDirection]::InOut)
        $pipe.Connect(10000)
        $writer = New-Object System.IO.StreamWriter($pipe, $utf8, 1024, $true)
        $reader = New-Object System.IO.StreamReader($pipe, $utf8, $false, 1024, $true)
        $content = [System.IO.File]::ReadAllText($full, $utf8)
        $request = @{ kind = $Kind; path = $full; content = $content } | ConvertTo-Json -Compress
        $writer.WriteLine($request)
        $writer.Flush()
        $answer = $reader.ReadLine() | ConvertFrom-Json
        if (-not $answer.accepted) { exit 1 }
        [System.IO.File]::WriteAllText($full, $answer.content, $utf8)
        exit 0
        """;

    private readonly string directory = TempDirectory.Create("rebase-editor");

    public RebaseTestEditor()
    {
        File.WriteAllText(System.IO.Path.Combine(directory, ScriptName), Script);
    }

    /// <summary>The editors git runs, written as the shell commands git expects.</summary>
    public RebaseEditorOptions Options
    {
        get
        {
            string powerShell = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), PowerShellRelativePath).Replace('\\', '/');
            string script = System.IO.Path.Combine(directory, ScriptName).Replace('\\', '/');
            string command = $"\"{powerShell}\" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\"";
            return new RebaseEditorOptions(command + " " + RebaseEditorProtocol.TodoKind, command + " " + RebaseEditorProtocol.MessageKind);
        }
    }

    public void Dispose()
    {
        TempDirectory.Delete(directory);
    }
}
