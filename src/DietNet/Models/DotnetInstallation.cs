using System.Collections.Generic;

namespace DietNet.Models;

/// <summary>A resolved dotnet root and the SDKs/runtimes discovered under it.</summary>
public sealed class DotnetInstallation
{
    public required string RootPath { get; init; }

    /// <summary>How the root was resolved (env var, well-known path, manual).</summary>
    public required string Source { get; init; }

    public IReadOnlyList<SdkInfo> Sdks { get; init; } = [];
    public IReadOnlyList<RuntimeInfo> Runtimes { get; init; } = [];
}

public sealed record SdkInfo(string Version, string Path);

public sealed record RuntimeInfo(string Name, string Version, string Path);
