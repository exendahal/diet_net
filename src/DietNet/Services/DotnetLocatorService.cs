using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Resolves the dotnet root per platform and enumerates SDKs/runtimes. SDK and
/// runtime discovery reads the on-disk layout (sdk/*, shared/*/*) rather than
/// shelling out, so it works even when the located root is not the one on PATH
/// and never blocks on a child process.
/// </summary>
public sealed class DotnetLocatorService : IDotnetLocatorService
{
    public IReadOnlyList<string> WellKnownRoots => GetWellKnownRoots();

    public Task<DotnetInstallation?> LocateAsync()
    {
        return Task.Run(() =>
        {
            // 1) DOTNET_ROOT wins (FR-1.1).
            var envRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (IsValidRoot(envRoot))
                return Load(envRoot!, "DOTNET_ROOT environment variable");

            // 2) Well-known platform locations.
            foreach (var candidate in GetWellKnownRoots())
            {
                if (IsValidRoot(candidate))
                    return Load(candidate, "Default install location");
            }

            // 3) Resolve via the dotnet executable on PATH as a last resort.
            var onPath = ResolveViaPath();
            if (IsValidRoot(onPath))
                return Load(onPath!, "Resolved from PATH");

            return (DotnetInstallation?)null;
        });
    }

    public Task<DotnetInstallation?> LoadFromPathAsync(string rootPath)
    {
        return Task.Run(() =>
            IsValidRoot(rootPath)
                ? Load(rootPath, "Manually selected")
                : (DotnetInstallation?)null);
    }

    private static DotnetInstallation Load(string root, string source) => new()
    {
        RootPath = Path.GetFullPath(root),
        Source = source,
        Sdks = EnumerateSdks(root),
        Runtimes = EnumerateRuntimes(root),
    };

    private static bool IsValidRoot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        // A real dotnet root contains the host executable and at least one of the
        // canonical subfolders. This avoids treating an arbitrary folder as valid.
        var hasHost = File.Exists(Path.Combine(path, DotnetExecutableName));
        var hasLayout = Directory.Exists(Path.Combine(path, "sdk"))
                        || Directory.Exists(Path.Combine(path, "shared"))
                        || Directory.Exists(Path.Combine(path, "packs"));
        return hasHost || hasLayout;
    }

    private static IReadOnlyList<SdkInfo> EnumerateSdks(string root)
    {
        var sdkDir = Path.Combine(root, "sdk");
        if (!Directory.Exists(sdkDir))
            return [];

        return SafeEnumerateDirectories(sdkDir)
            .Select(d => new SdkInfo(Path.GetFileName(d), d))
            .Where(s => !string.IsNullOrEmpty(s.Version) && char.IsDigit(s.Version[0]))
            // Sort by parsed version, not string — otherwise "10.0.x" sorts before
            // "5.0.x" and the newest SDK is misidentified.
            .OrderBy(s => ParseVersionKey(s.Version))
            .ThenBy(s => s.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Turn an SDK/runtime folder name into a sortable <see cref="Version"/>, dropping
    /// any pre-release/build suffix (e.g. "8.0.100-preview.3" → 8.0.100). Unparseable
    /// values sort first as 0.0.
    /// </summary>
    private static Version ParseVersionKey(string version)
    {
        var core = version.Split('-', '+')[0];
        return Version.TryParse(core, out var parsed) ? parsed : new Version(0, 0);
    }

    private static IReadOnlyList<RuntimeInfo> EnumerateRuntimes(string root)
    {
        var sharedDir = Path.Combine(root, "shared");
        if (!Directory.Exists(sharedDir))
            return [];

        var runtimes = new List<RuntimeInfo>();
        foreach (var runtimeFamily in SafeEnumerateDirectories(sharedDir))
        {
            var familyName = Path.GetFileName(runtimeFamily);
            foreach (var versionDir in SafeEnumerateDirectories(runtimeFamily))
            {
                var version = Path.GetFileName(versionDir);
                if (!string.IsNullOrEmpty(version) && char.IsDigit(version[0]))
                    runtimes.Add(new RuntimeInfo(familyName, version, versionDir));
            }
        }

        return runtimes
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => ParseVersionKey(r.Version))
            .ThenBy(r => r.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<string> SafeEnumerateDirectories(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IReadOnlyList<string> GetWellKnownRoots()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var roots = new List<string>();
            var pf = Environment.GetEnvironmentVariable("ProgramFiles");
            var pfx86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (!string.IsNullOrEmpty(pf)) roots.Add(Path.Combine(pf, "dotnet"));
            if (!string.IsNullOrEmpty(pfx86)) roots.Add(Path.Combine(pfx86, "dotnet"));
            roots.Add(@"C:\Program Files\dotnet");
            roots.Add(@"C:\Program Files (x86)\dotnet");
            return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return ["/usr/local/share/dotnet", "/opt/homebrew/share/dotnet"];
        }

        // Linux and anything else.
        return ["/usr/share/dotnet", "/usr/lib/dotnet", "/opt/dotnet"];
    }

    private static string? ResolveViaPath()
    {
        // Walk PATH looking for the dotnet host, then take its directory as the root.
        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVar))
            return null;

        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), DotnetExecutableName);
            if (File.Exists(candidate))
                return dir.Trim();
        }

        return null;
    }

    private static string DotnetExecutableName =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "dotnet.exe" : "dotnet";
}
