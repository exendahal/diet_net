namespace DietNet.Models;

/// <summary>
/// An installed workload as reported by <c>dotnet workload list</c> (FR-3.1).
/// </summary>
public sealed record WorkloadInfo(
    string Id,
    string ManifestVersion,
    string Source);
