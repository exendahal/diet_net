namespace DietNet.Services;

public interface ISdkUninstallService
{
    /// <summary>
    /// Work out how to uninstall a specific SDK version on this machine. There is no
    /// <c>dotnet sdk uninstall</c> command, so removal goes through Microsoft's official
    /// <c>dotnet-core-uninstall</c> tool when it's present (Windows/macOS only). When the
    /// tool is missing — or the OS is Linux — the plan carries copyable guidance instead
    /// of an in-app action, keeping to DietNet's "official tooling only, no raw deletes" rule.
    /// </summary>
    SdkUninstallPlan PlanUninstall(string sdkVersion);
}

/// <summary>How DietNet can (or can't) remove a given SDK version on this OS.</summary>
public sealed class SdkUninstallPlan
{
    /// <summary>True when DietNet can run the uninstall itself (tool found on a supported OS).</summary>
    public required bool CanRunInApp { get; init; }

    /// <summary>Full path to <c>dotnet-core-uninstall</c> when found; otherwise null.</summary>
    public string? ToolPath { get; init; }

    /// <summary>Arguments passed to the tool when running in-app (includes <c>--yes</c>).</summary>
    public string ToolArguments { get; init; } = string.Empty;

    /// <summary>The command shown to the user (and copied to the clipboard as a fallback).</summary>
    public required string CommandText { get; init; }

    /// <summary>Human guidance shown when the uninstall can't be run in-app.</summary>
    public string Guidance { get; init; } = string.Empty;

    /// <summary>True on Linux, where the tool isn't supported and guidance differs.</summary>
    public bool IsLinux { get; init; }
}
