using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace DietNet.Services;

/// <summary>
/// Locates Microsoft's <c>dotnet-core-uninstall</c> tool and builds the command to
/// remove a specific SDK version. The tool supports Windows and macOS only and can
/// only remove SDKs installed by the standard installers (and, on macOS, those under
/// <c>/usr/local/share/dotnet</c>); Linux falls back to package-manager guidance.
/// </summary>
public sealed class SdkUninstallService : ISdkUninstallService
{
    private const string ReleasesUrl = "https://aka.ms/dotnet-core-uninstall-tool";

    public SdkUninstallPlan PlanUninstall(string sdkVersion)
    {
        var version = sdkVersion.Trim();

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            var major = MajorMinor(version);
            return new SdkUninstallPlan
            {
                CanRunInApp = false,
                IsLinux = true,
                // Not a runnable in-app command; shown for the user to adapt.
                CommandText = $"sudo apt-get remove dotnet-sdk-{major}",
                Guidance =
                    "The .NET Uninstall Tool doesn't support Linux. Remove the SDK with the package " +
                    "manager you installed it with, for example:\n\n" +
                    $"  • apt:  sudo apt-get remove dotnet-sdk-{major}\n" +
                    $"  • dnf:  sudo dnf remove dotnet-sdk-{major}\n\n" +
                    "If you installed from a tarball or the install script, delete the matching " +
                    $"'sdk/{version}' folder under your dotnet root by hand.",
            };
        }

        var toolPath = LocateUninstallTool();
        // Version is a positional argument; --sdk scopes it to SDKs; --yes skips the
        // tool's interactive confirmation (we confirm in-app instead, and the elevated
        // child has no console to answer a prompt).
        var displayCommand = $"dotnet-core-uninstall remove {version} --sdk";
        var toolArguments = $"remove {version} --sdk --yes";

        if (toolPath is null)
        {
            return new SdkUninstallPlan
            {
                CanRunInApp = false,
                CommandText = displayCommand,
                Guidance =
                    "The official .NET Uninstall Tool (dotnet-core-uninstall) isn't installed. " +
                    $"Install it from {ReleasesUrl} " +
                    (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                        ? "(or: winget install --id Microsoft.DotNet.UninstallTool)"
                        : "(macOS tarball)") +
                    ", then run the command above from an elevated/sudo shell.",
            };
        }

        return new SdkUninstallPlan
        {
            CanRunInApp = true,
            ToolPath = toolPath,
            ToolArguments = toolArguments,
            CommandText = displayCommand,
        };
    }

    /// <summary>Search PATH and the standard install locations for the uninstall tool.</summary>
    private static string? LocateUninstallTool()
    {
        var exeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "dotnet-core-uninstall.exe"
            : "dotnet-core-uninstall";

        foreach (var dir in CandidateDirectories())
        {
            if (string.IsNullOrWhiteSpace(dir))
                continue;
            try
            {
                var candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch (ArgumentException)
            {
                // Malformed PATH entry — skip it.
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        // 1) Everything on PATH.
        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathVar))
        {
            foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                yield return dir.Trim();
        }

        // 2) Well-known install locations the MSI / tarball use.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var pf = Environment.GetEnvironmentVariable("ProgramFiles");
            var pfx86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (!string.IsNullOrEmpty(pf)) yield return Path.Combine(pf, "dotnet-core-uninstall");
            if (!string.IsNullOrEmpty(pfx86)) yield return Path.Combine(pfx86, "dotnet-core-uninstall");
        }
        else
        {
            yield return "/usr/local/bin";
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
                yield return Path.Combine(home, "dotnet-core-uninstall");
        }
    }

    /// <summary>"8.0.100" → "8.0" for package-manager guidance; falls back to the input.</summary>
    private static string MajorMinor(string version)
    {
        var core = version.Split('-', '+')[0];
        var parts = core.Split('.');
        return parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : core;
    }
}
