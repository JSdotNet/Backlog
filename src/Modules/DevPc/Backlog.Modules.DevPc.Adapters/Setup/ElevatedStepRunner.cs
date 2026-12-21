using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Setup;

namespace Backlog.Modules.DevPc.Adapters.Setup;

/// <summary>
/// Runs one administrator step as an elevated process of its own: a small PowerShell script that starts
/// the command, writes everything it prints to an output file and its exit code to a result file, which
/// this app reads back once the process ends. Windows asks for permission once, for that process; the
/// app itself keeps running without those rights.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed class ElevatedStepRunner
{
    /// <summary><c>ERROR_CANCELLED</c>: the person said no to Windows' question.</summary>
    private const int Cancelled = 1223;

    private readonly string _folder;
    private readonly Func<ProcessStartInfo, CancellationToken, Task<int>> _start;

    /// <param name="folder">Where the script and its files are written, <see cref="DevPcsFolders.ElevatedFolder"/>.</param>
    /// <param name="start">Starts a process and waits for its exit code; a real elevated process when null.</param>
    public ElevatedStepRunner(string folder, Func<ProcessStartInfo, CancellationToken, Task<int>>? start = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        _folder = folder;
        _start = start ?? StartElevatedAsync;
    }

    /// <summary>Runs <paramref name="fileName"/> with <paramref name="arguments"/> elevated and reads its output back.</summary>
    /// <param name="name">A file-safe stem for this step's files.</param>
    public async Task<SetupStepOutcome> RunAsync(string name, string fileName, IReadOnlyList<string> arguments, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        Directory.CreateDirectory(_folder);
        var stem = Path.Combine(_folder, $"{SafeName(name)}-{Guid.NewGuid():N}");
        var script = stem + ".ps1";
        var output = stem + ".output.txt";
        var result = stem + ".result.txt";

        await File.WriteAllTextAsync(script, Script(fileName, arguments, output, result), Encoding.UTF8, ct).ConfigureAwait(false);

        try
        {
            await _start(LaunchFor(script), ct).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Cancelled)
        {
            return new SetupStepOutcome(SetupStepResult.Failed, "Windows did not get permission to run this step as administrator.");
        }
        catch (Win32Exception ex)
        {
            return new SetupStepOutcome(SetupStepResult.Failed, $"The step could not start: {ex.Message}");
        }
        finally
        {
            Delete(script);
        }

        var outcome = ReadBack(output, result);
        Delete(output);
        Delete(result);

        return outcome;
    }

    /// <summary>Removes a step's file; what it held is in the saved run.</summary>
    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file still held is left behind; every step writes files of its own.
        }
    }

    /// <summary>How the elevated process is started: PowerShell, through the shell with the <c>runas</c>
    /// verb so Windows asks, without a window, running the step's script.</summary>
    public static ProcessStartInfo LaunchFor(string script) =>
        new("powershell.exe")
        {
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

    /// <summary>
    /// The script the elevated process runs: the command with every stream sent to
    /// <paramref name="outputPath"/>, then its exit code into <paramref name="resultPath"/>. Each value is
    /// a single-quoted PowerShell string, so nothing in it is read as code.
    /// </summary>
    public static string Script(string fileName, IReadOnlyList<string> arguments, string outputPath, string resultPath)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var call = string.Join(' ', new[] { fileName }.Concat(arguments).Select(Quote));

        return $$"""
            $ErrorActionPreference = 'Continue'
            $code = 1
            try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
            try {
                & {{call}} *>&1 | Out-File -FilePath {{Quote(outputPath)}} -Encoding utf8
                $code = if ($null -eq $LASTEXITCODE) { 0 } else { $LASTEXITCODE }
            } catch {
                $_ | Out-File -FilePath {{Quote(outputPath)}} -Encoding utf8 -Append
            }
            Set-Content -Path {{Quote(resultPath)}} -Value $code -Encoding ascii
            exit $code
            """;
    }

    /// <summary>How the step ended, from the files the elevated process wrote; failed when the result
    /// file is missing, since then the step never got to the end.</summary>
    public static SetupStepOutcome ReadBack(string outputPath, string resultPath)
    {
        var output = File.Exists(outputPath) ? File.ReadAllText(outputPath).Trim() : string.Empty;

        if (!File.Exists(resultPath) || !int.TryParse(File.ReadAllText(resultPath).Trim(), out var code))
        {
            return new SetupStepOutcome(SetupStepResult.Failed, "The step ended without writing its result.", output);
        }

        return new SetupStepOutcome(SetupExitCodes.ToResult(code), SetupExitCodes.Describe(code), output);
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string SafeName(string name) =>
        new([.. name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')]);

    private static async Task<int> StartElevatedAsync(ProcessStartInfo start, CancellationToken ct)
    {
        using var process = Process.Start(start) ?? throw new Win32Exception("Windows started no process.");
        await process.WaitForExitAsync(ct).ConfigureAwait(false);

        return process.ExitCode;
    }
}
