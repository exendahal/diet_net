using System;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IStorageScannerService
{
    /// <summary>
    /// Scan the dotnet root and produce a per-category / per-pack size breakdown
    /// (FR-2). Runs off the UI thread, reports progress, and is cancellable.
    /// Permission errors are skipped rather than failing the scan (FR-2.8).
    /// </summary>
    Task<ScanResult> ScanAsync(
        string rootPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Recursively measure a single directory's size (used for external caches, FR-6).</summary>
    Task<long> MeasureDirectorySizeAsync(string path, CancellationToken cancellationToken = default);
}
