using System.Collections.Generic;

namespace DietNet.Models;

/// <summary>
/// A node in the dotnet storage breakdown tree. Top-level nodes are the well-known
/// category folders (packs, sdk, shared, …); children are individual packs and their
/// version subfolders (FR-2.1, FR-2.2).
/// </summary>
public sealed class StorageNode
{
    public required string Name { get; init; }

    /// <summary>Absolute path on disk (used for informational display only).</summary>
    public required string Path { get; init; }

    public long SizeBytes { get; set; }

    /// <summary>Bytes that could not be measured due to permission errors (FR-2.8).</summary>
    public long UnmeasuredBytes { get; set; }

    public int FileCount { get; set; }

    public StorageCategory Category { get; init; } = StorageCategory.Other;

    public List<StorageNode> Children { get; } = [];

    public bool HasChildren => Children.Count > 0;
}

/// <summary>Well-known top-level areas under the dotnet root, used for iconography/color.</summary>
public enum StorageCategory
{
    Packs,
    Sdk,
    Shared,
    Manifests,
    Templates,
    Metadata,
    LibraryPacks,
    Other
}
