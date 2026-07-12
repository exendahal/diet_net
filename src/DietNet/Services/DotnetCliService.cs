using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Runs <c>dotnet</c> commands via <see cref="ProcessRunner"/>. The workload-list
/// parser is deliberately tolerant (Risk table): it reads the human table format,
/// which is stable across SDK bands, and simply yields nothing if the shape drifts
/// rather than throwing.
/// </summary>
public sealed partial class DotnetCliService : IDotnetCliService
{
    public string ResolveDotnetExecutable(string dotnetRoot)
    {
        var exeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "dotnet.exe" : "dotnet";
        var candidate = Path.Combine(dotnetRoot, exeName);
        return File.Exists(candidate) ? candidate : exeName; // fall back to PATH
    }

    public async Task<IReadOnlyList<WorkloadInfo>> ListWorkloadsAsync(
        string dotnetRoot,
        CancellationToken cancellationToken = default)
    {
        var exe = ResolveDotnetExecutable(dotnetRoot);
        var result = await ProcessRunner
            .RunAsync(exe, "workload list", cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        // Even on non-zero exit we try to parse whatever came back.
        return ParseWorkloadList(result.StandardOutput);
    }

    public Task<CliResult> RunAsync(
        string dotnetRoot,
        string arguments,
        Action<string>? onOutput = null,
        Action<string>? onError = null,
        CancellationToken cancellationToken = default)
    {
        var exe = ResolveDotnetExecutable(dotnetRoot);
        return ProcessRunner.RunAsync(exe, arguments, onOutput, onError, cancellationToken);
    }

    internal static IReadOnlyList<WorkloadInfo> ParseWorkloadList(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return [];

        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var workloads = new List<WorkloadInfo>();
        var inTable = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            // The dashed separator marks the start of data rows.
            if (DashedSeparator().IsMatch(trimmed))
            {
                inTable = true;
                continue;
            }

            if (!inTable)
                continue;

            // Table ends at a blank line or the trailing hint text.
            if (trimmed.Length == 0 || trimmed.StartsWith("Use ", StringComparison.OrdinalIgnoreCase))
                break;

            var columns = ColumnSplit().Split(trimmed);
            if (columns.Length == 0 || columns[0].Length == 0)
                continue;

            var id = columns[0];
            var manifest = columns.Length > 1 ? columns[1] : string.Empty;
            var source = columns.Length > 2 ? string.Join(' ', columns.Skip(2)) : string.Empty;
            workloads.Add(new WorkloadInfo(id, manifest, source));
        }

        return workloads;
    }

    [GeneratedRegex(@"^-{3,}")]
    private static partial Regex DashedSeparator();

    // Two or more spaces separate columns in the workload table.
    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex ColumnSplit();
}
