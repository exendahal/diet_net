namespace DietNet.Models;

/// <summary>
/// A developer cache that lives outside the dotnet root (NuGet global packages,
/// Android SDK, Xcode data). Shown as informational size with a copyable cleanup
/// command (FR-6); some support an in-app clear via an official CLI (v2).
/// </summary>
public sealed class ExternalCache
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Path { get; init; }
    public bool Exists { get; init; }
    public long SizeBytes { get; set; }

    /// <summary>A copyable shell command that safely clears this cache (FR-6.2).</summary>
    public required string CleanupCommand { get; init; }

    /// <summary>True when DietNet can clear it in-app, via <see cref="ClearArguments"/> or <see cref="ClearPath"/>.</summary>
    public bool SupportsInAppClear => ClearArguments is not null || ClearPath is not null;

    /// <summary>dotnet arguments for the in-app clear (when supported).</summary>
    public string? ClearArguments { get; init; }

    /// <summary>A pure-cache folder whose contents DietNet deletes itself (the folder is kept).</summary>
    public string? ClearPath { get; init; }

    /// <summary>What the user loses by clearing, shown in the confirm dialog.</summary>
    public string ClearConsequence { get; init; } = "";

    public ExternalCacheKind Kind { get; init; } = ExternalCacheKind.Other;
}

public enum ExternalCacheKind
{
    NuGet,
    Android,
    Xcode,
    Other
}
