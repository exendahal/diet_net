using System;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IElevationService
{
    /// <summary>
    /// True if cleanup on this dotnet root will need elevated rights, i.e. the
    /// current user cannot write under the root (FR-5.2). Read-only scanning never
    /// needs this (FR-5.1).
    /// </summary>
    bool RequiresElevation(string dotnetRoot);

    /// <summary>
    /// Run <c>dotnet &lt;arguments&gt;</c> with an OS elevation prompt (UAC / osascript /
    /// pkexec). Output is captured and surfaced through the callbacks once available.
    /// Throws <see cref="ElevationDeclinedException"/> if the user declines (FR-5.4).
    /// </summary>
    Task<CliResult> RunElevatedAsync(
        string dotnetExecutable,
        string arguments,
        Action<string>? onOutput = null,
        Action<string>? onError = null,
        CancellationToken cancellationToken = default);

    /// <summary>A copyable manual command (e.g. <c>sudo …</c>) as a universal fallback.</summary>
    string BuildManualElevatedCommand(string dotnetExecutable, string arguments);
}

/// <summary>Raised when the user cancels the OS elevation prompt.</summary>
public sealed class ElevationDeclinedException(string message) : Exception(message);
