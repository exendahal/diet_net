using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Platform-specific elevated execution. Elevation is requested per action
/// (FR-5.3), never at startup. On Windows the elevated child cannot have its
/// stdio redirected (UAC + ShellExecute), so its output is routed through temp
/// files and replayed once the process exits.
/// </summary>
public sealed class ElevationService : IElevationService
{
    public bool RequiresElevation(string dotnetRoot)
    {
        // Probe whether we can create a file under the root. If we can, cleanup
        // (which mutates packs/metadata under the root) won't need elevation.
        try
        {
            var probe = Path.Combine(dotnetRoot, $".dietnet-write-probe-{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return false;
        }
        catch (Exception ex) when (
            ex is UnauthorizedAccessException
                or IOException
                or System.Security.SecurityException)
        {
            return true;
        }
    }

    public Task<CliResult> RunElevatedAsync(
        string dotnetExecutable,
        string arguments,
        Action<string>? onOutput = null,
        Action<string>? onError = null,
        CancellationToken cancellationToken = default)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return RunElevatedWindowsAsync(dotnetExecutable, arguments, onOutput, onError, cancellationToken);

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return RunElevatedMacAsync(dotnetExecutable, arguments, onOutput, onError, cancellationToken);

        return RunElevatedLinuxAsync(dotnetExecutable, arguments, onOutput, onError, cancellationToken);
    }

    public string BuildManualElevatedCommand(string dotnetExecutable, string arguments)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return $"Start-Process '{dotnetExecutable}' -ArgumentList '{arguments}' -Verb RunAs";

        return $"sudo \"{dotnetExecutable}\" {arguments}";
    }

    // ---- Windows: UAC via ShellExecute + Verb=runas, output via temp files ----
    private static async Task<CliResult> RunElevatedWindowsAsync(
        string dotnetExecutable,
        string arguments,
        Action<string>? onOutput,
        Action<string>? onError,
        CancellationToken cancellationToken)
    {
        var outFile = Path.Combine(Path.GetTempPath(), $"dietnet-out-{Guid.NewGuid():N}.log");
        var errFile = Path.Combine(Path.GetTempPath(), $"dietnet-err-{Guid.NewGuid():N}.log");

        // cmd wrapper so we can redirect the elevated child's streams to files.
        var cmdArgs = $"/c \"\"{dotnetExecutable}\" {arguments} > \"{outFile}\" 2> \"{errFile}\"\"";

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = cmdArgs,
            UseShellExecute = true,   // required for the runas verb
            Verb = "runas",           // triggers the UAC prompt
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new ElevationDeclinedException("The elevated process could not be started.");
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            var stdout = await ReadAllTextSafeAsync(outFile).ConfigureAwait(false);
            var stderr = await ReadAllTextSafeAsync(errFile).ConfigureAwait(false);
            ReplayLines(stdout, onOutput);
            ReplayLines(stderr, onError);
            return new CliResult(process.ExitCode, stdout, stderr);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // ERROR_CANCELLED — the user dismissed the UAC prompt.
            throw new ElevationDeclinedException("Elevation was cancelled at the UAC prompt.");
        }
        finally
        {
            TryDelete(outFile);
            TryDelete(errFile);
        }
    }

    // ---- macOS: osascript "with administrator privileges" ----
    private static async Task<CliResult> RunElevatedMacAsync(
        string dotnetExecutable,
        string arguments,
        Action<string>? onOutput,
        Action<string>? onError,
        CancellationToken cancellationToken)
    {
        var inner = $"{ShellQuote(dotnetExecutable)} {arguments}".Replace("\"", "\\\"");
        var script = $"do shell script \"{inner}\" with administrator privileges";
        var result = await ProcessRunner
            .RunAsync("osascript", $"-e \"{script.Replace("\"", "\\\"")}\"",
                onOutput, onError, cancellationToken)
            .ConfigureAwait(false);

        // osascript returns -128 / "User canceled" when the prompt is dismissed.
        if (result.ExitCode != 0 && result.StandardError.Contains("User canceled", StringComparison.OrdinalIgnoreCase))
            throw new ElevationDeclinedException("Elevation was cancelled at the authentication prompt.");

        return result;
    }

    // ---- Linux: pkexec ----
    private static async Task<CliResult> RunElevatedLinuxAsync(
        string dotnetExecutable,
        string arguments,
        Action<string>? onOutput,
        Action<string>? onError,
        CancellationToken cancellationToken)
    {
        var result = await ProcessRunner
            .RunAsync("pkexec", $"{ShellQuote(dotnetExecutable)} {arguments}",
                onOutput, onError, cancellationToken)
            .ConfigureAwait(false);

        // pkexec exits 126 (dismissed) / 127 (auth failed/not authorized).
        if (result.ExitCode is 126 or 127)
            throw new ElevationDeclinedException("Elevation was cancelled or not authorized (pkexec).");

        return result;
    }

    private static void ReplayLines(string text, Action<string>? sink)
    {
        if (sink is null || string.IsNullOrEmpty(text))
            return;

        foreach (var line in text.Split('\n'))
        {
            var l = line.TrimEnd('\r');
            if (l.Length > 0)
                sink(l);
        }
    }

    private static async Task<string> ReadAllTextSafeAsync(string path)
    {
        try
        {
            return File.Exists(path)
                ? await File.ReadAllTextAsync(path, Encoding.UTF8).ConfigureAwait(false)
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* best effort */ }
    }

    private static string ShellQuote(string value) =>
        value.Contains(' ') ? $"\"{value}\"" : value;
}
