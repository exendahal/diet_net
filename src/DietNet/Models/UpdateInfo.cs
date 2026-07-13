namespace DietNet.Models;

/// <summary>
/// Describes a newer DietNet release found on GitHub, together with the download
/// asset that matches the running platform. Produced by the update service and
/// consumed by the view model to drive the "update available" banner.
/// </summary>
public sealed class UpdateInfo
{
    /// <summary>The release version without a leading 'v' (e.g. "1.2.0").</summary>
    public required string Version { get; init; }

    /// <summary>Display tag as published (e.g. "v1.2.0").</summary>
    public required string TagName { get; init; }

    /// <summary>Human-readable release notes (GitHub release body, may be markdown).</summary>
    public string ReleaseNotes { get; init; } = string.Empty;

    /// <summary>The release's web page, for "View on GitHub".</summary>
    public required string ReleaseUrl { get; init; }

    /// <summary>Direct download URL of the asset matching this platform.</summary>
    public required string DownloadUrl { get; init; }

    /// <summary>File name of the matching asset (e.g. "DietNet-windows-x64-1.2.0.zip").</summary>
    public required string AssetName { get; init; }

    /// <summary>Asset size in bytes as reported by GitHub (0 if unknown).</summary>
    public long AssetSizeBytes { get; init; }
}

/// <summary>Outcome of an update check.</summary>
public enum UpdateCheckStatus
{
    /// <summary>The running build is the latest published release.</summary>
    UpToDate,

    /// <summary>A newer release is available (see <see cref="UpdateCheckResult.Update"/>).</summary>
    UpdateAvailable,

    /// <summary>The check could not be completed (see <see cref="UpdateCheckResult.Message"/>).</summary>
    Failed,
}

/// <summary>Result of <see cref="Services.IUpdateService.CheckForUpdateAsync"/>.</summary>
public sealed class UpdateCheckResult
{
    public required UpdateCheckStatus Status { get; init; }

    /// <summary>Populated only when <see cref="Status"/> is <see cref="UpdateCheckStatus.UpdateAvailable"/>.</summary>
    public UpdateInfo? Update { get; init; }

    /// <summary>A short explanation, shown for failures or when no matching asset exists.</summary>
    public string Message { get; init; } = string.Empty;

    public static UpdateCheckResult UpToDate { get; } = new() { Status = UpdateCheckStatus.UpToDate };
    public static UpdateCheckResult Available(UpdateInfo update) =>
        new() { Status = UpdateCheckStatus.UpdateAvailable, Update = update };
    public static UpdateCheckResult Fail(string message) =>
        new() { Status = UpdateCheckStatus.Failed, Message = message };
}
