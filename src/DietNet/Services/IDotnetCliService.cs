using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IDotnetCliService
{
    /// <summary>List installed workloads (FR-3.1). Tolerant of output-format drift.</summary>
    Task<IReadOnlyList<WorkloadInfo>> ListWorkloadsAsync(
        string dotnetRoot,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Run a <c>dotnet</c> subcommand, streaming stdout/stderr lines live (FR-4.3).
    /// Used for cleanup operations. Does not attempt elevation itself.
    /// </summary>
    Task<CliResult> RunAsync(
        string dotnetRoot,
        string arguments,
        Action<string>? onOutput = null,
        Action<string>? onError = null,
        CancellationToken cancellationToken = default);

    /// <summary>Full path to the dotnet host executable within a root, if present.</summary>
    string ResolveDotnetExecutable(string dotnetRoot);
}
