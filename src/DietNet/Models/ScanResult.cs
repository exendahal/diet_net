using System.Collections.Generic;

namespace DietNet.Models;

/// <summary>Outcome of a full storage scan of the dotnet root.</summary>
public sealed class ScanResult
{
    public required string RootPath { get; init; }
    public required IReadOnlyList<StorageNode> Categories { get; init; }
    public long TotalBytes { get; init; }
    public long UnmeasuredBytes { get; init; }
    public int TotalFiles { get; init; }
}

/// <summary>Progress payload reported off-thread during a scan (NFR-1).</summary>
public readonly record struct ScanProgress(string CurrentPath, long BytesSoFar, int FilesSoFar);
