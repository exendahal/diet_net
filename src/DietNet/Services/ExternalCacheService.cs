using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Discovers developer caches that sit outside the dotnet root and measures their
/// size. NuGet caches are cleared in-app via the official <c>dotnet nuget locals</c> command;
/// pure-cache folders (Xamarin logs, setup leftovers, Xcode DerivedData) are emptied in-app; installs
/// (Android SDK, emulators, global tools, Xcode archives) only get copyable commands.
/// </summary>
public sealed class ExternalCacheService(IStorageScannerService scanner) : IExternalCacheService
{
    public async Task<IReadOnlyList<ExternalCache>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var candidates = BuildCandidates();
        var present = candidates.Where(c => c.Exists).ToList();

        // Measure sizes in parallel; each measure is itself parallel-friendly.
        await Task.WhenAll(present.Select(async cache =>
        {
            cache.SizeBytes = await scanner
                .MeasureDirectorySizeAsync(cache.Path, cancellationToken)
                .ConfigureAwait(false);
        }));

        return present.OrderByDescending(c => c.SizeBytes).ToList();
    }

    /// <summary>
    /// Deletes the files and subfolders inside <paramref name="path"/>, keeping the folder itself.
    /// Links are removed without following them; read-only files are deleted too.
    /// Items that cannot be deleted (in use, no permission) are skipped and counted.
    /// </summary>
    /// <param name="path">The cache folder to empty.</param>
    /// <returns>The number of items that could not be deleted.</returns>
    /// <exception cref="InvalidOperationException">The folder holds a signing key; nothing is deleted.</exception>
    public static int DeleteFolderContents(string path)
    {
        // A cache never holds signing keys. If one is found, the path is wrong: delete nothing.
        var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        var key = Directory.EnumerateFiles(path, "*", all).FirstOrDefault(IsSigningKey);
        if (key is not null)
            throw new InvalidOperationException($"Refusing to clear {path}: it contains the signing key {key}.");

        return DeleteContents(path);
    }

    private static readonly string[] _SigningKeyExtensions = [".keystore", ".jks", ".p12", ".pfx", ".keyinfo", ".mobileprovision", ".snk"];

    private static bool IsSigningKey(string file) =>
        _SigningKeyExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    private static int DeleteContents(string path)
    {
        var failed = 0;
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            try
            {
                var isLink = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
                if (entry is DirectoryInfo dir && !isLink)
                {
                    var inner = DeleteContents(dir.FullName);
                    if (inner > 0)
                    {
                        failed += inner;
                        continue;
                    }
                }

                if (!isLink && (entry.Attributes & FileAttributes.ReadOnly) != 0)
                    entry.Attributes &= ~FileAttributes.ReadOnly;

                entry.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
            }
        }
        return failed;
    }

    private const string _DotnetSetupFolder = "dotnet-sdk-advertising-temp";

    /// <summary>
    /// Finds the randomly named temp folders where Visual Studio and .NET setup leave their downloaded installers.
    /// A folder counts only when everything in it is a setup package, and nothing was added in the last day,
    /// so a running setup and other programs' temp files are left alone.
    /// </summary>
    /// <param name="tempPath">The user's temp folder.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns>One clearable cache per folder.</returns>
    public static IEnumerable<ExternalCache> FindSetupLeftovers(string tempPath, DateTime utcNow)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var all = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = true };

        foreach (var folder in new DirectoryInfo(tempPath).EnumerateDirectories("*", options))
        {
            if (utcNow - folder.LastWriteTimeUtc < TimeSpan.FromDays(1))
                continue;

            // Links count too, and never match, so a folder that holds one is skipped.
            var entries = folder.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }).ToList();
            var isDotnet = entries.Count == 1 && IsPlainFolder(entries[0]) && entries[0].Name == _DotnetSetupFolder;
            var isVisualStudio = entries.Count > 0 && entries.All(e => IsPlainFolder(e) && Regex.IsMatch(e.Name, @"\.[0-9A-F]{20}$"));

            if ((!isDotnet && !isVisualStudio) || !folder.EnumerateFiles("*", all).Any())
                continue;

            yield return new ExternalCache
            {
                Name = isDotnet ? ".NET setup leftovers" : "Visual Studio setup leftovers",
                Description = $"Installers left in Temp by an update on {folder.LastWriteTime:yyyy-MM-dd}",
                Path = folder.FullName,
                Exists = true,
                Kind = ExternalCacheKind.Other,
                CleanupCommand = $"rmdir /s /q \"{folder.FullName}\"",
                ClearPath = folder.FullName,
                ClearConsequence = "Setup downloads these again if it needs them. Installed SDKs, workloads and Visual Studio are not affected.",
            };
        }
    }

    private static bool IsPlainFolder(FileSystemInfo entry) =>
        entry is DirectoryInfo && (entry.Attributes & FileAttributes.ReparsePoint) == 0;

    private static List<ExternalCache> BuildCandidates()
    {
        var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var caches = new List<ExternalCache>();

        // ---- NuGet global packages ----
        var nugetPath = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(nugetPath))
            nugetPath = Path.Combine(home, ".nuget", "packages");

        caches.Add(new ExternalCache
        {
            Name = "NuGet global packages",
            Description = "Downloaded NuGet packages shared across all projects",
            Path = nugetPath,
            Exists = Directory.Exists(nugetPath),
            Kind = ExternalCacheKind.NuGet,
            CleanupCommand = "dotnet nuget locals global-packages --clear",
            ClearArguments = "nuget locals global-packages --clear",
            ClearConsequence = "Packages will be re-downloaded the next time a project restores. This does not affect installed workloads.",
        });

        // ---- NuGet HTTP cache ----
        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var httpCachePath = Environment.GetEnvironmentVariable("NUGET_HTTP_CACHE_PATH");
        if (string.IsNullOrWhiteSpace(httpCachePath))
        {
            var nugetData = isWindows ? Path.Combine(localData, "NuGet") : Path.Combine(home, ".local", "share", "NuGet");
            httpCachePath = Path.Combine(nugetData, "v3-cache");
            if (!Directory.Exists(httpCachePath))
                httpCachePath = Path.Combine(nugetData, "http-cache");
        }

        caches.Add(new ExternalCache
        {
            Name = "NuGet HTTP cache",
            Description = "Cached NuGet feed responses and package downloads",
            Path = httpCachePath,
            Exists = Directory.Exists(httpCachePath),
            Kind = ExternalCacheKind.NuGet,
            CleanupCommand = "dotnet nuget locals http-cache --clear",
            ClearArguments = "nuget locals http-cache --clear",
            ClearConsequence = "Restores will query package feeds again. Installed packages are not affected.",
        });

        // ---- .NET global tools (installs, not a cache: uninstall per tool) ----
        var toolsPath = Path.Combine(home, ".dotnet", "tools");
        caches.Add(new ExternalCache
        {
            Name = ".NET global tools",
            Description = "Tools installed with dotnet tool install -g (not a cache)",
            Path = toolsPath,
            Exists = Directory.Exists(toolsPath),
            Kind = ExternalCacheKind.Other,
            CleanupCommand = "dotnet tool uninstall -g <package-id>",
        });

        // ---- Xamarin / .NET for Android logs ----
        // Only Logs is cleared: the parent folder holds "Mono for Android\debug.keystore",
        // the key that signs debug APKs. Losing it forces an uninstall on every test device.
        var xamarinPath = isWindows ? Path.Combine(localData, "Xamarin") : Path.Combine(home, ".local", "share", "Xamarin");
        var xamarinLogs = Path.Combine(xamarinPath, "Logs");
        caches.Add(new ExternalCache
        {
            Name = "Xamarin / Android logs",
            Description = "Build and device logs. The debug signing keystore next to it is never touched",
            Path = xamarinLogs,
            Exists = Directory.Exists(xamarinLogs),
            Kind = ExternalCacheKind.Android,
            CleanupCommand = isWindows ? $"rmdir /s /q \"{xamarinLogs}\"" : $"rm -rf \"{xamarinLogs}\"",
            ClearPath = xamarinLogs,
            ClearConsequence = "Old build and device logs are deleted. The debug keystore is kept.",
        });

        // ---- Visual Studio and .NET setup leftovers (Windows only) ----
        if (isWindows)
            caches.AddRange(FindSetupLeftovers(Path.GetTempPath(), DateTime.UtcNow));

        // ---- Android SDK ----
        var androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME")
                          ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        if (string.IsNullOrWhiteSpace(androidHome))
        {
            androidHome = isWindows
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
                : isMac
                    ? Path.Combine(home, "Library", "Android", "sdk")
                    : Path.Combine(home, "Android", "Sdk");
        }

        caches.Add(new ExternalCache
        {
            Name = "Android SDK",
            Description = "Android platforms, build-tools and system images",
            Path = androidHome,
            Exists = Directory.Exists(androidHome),
            Kind = ExternalCacheKind.Android,
            CleanupCommand = $"\"{Path.Combine(androidHome, "cmdline-tools", "latest", "bin", "sdkmanager")}\" --uninstall <package>",
        });

        // ---- Android AVD emulator images ----
        var avdHome = Environment.GetEnvironmentVariable("ANDROID_AVD_HOME");
        if (string.IsNullOrWhiteSpace(avdHome))
            avdHome = Path.Combine(home, ".android", "avd");

        caches.Add(new ExternalCache
        {
            Name = "Android emulators (AVD)",
            Description = "Android Virtual Device system images and snapshots",
            Path = avdHome,
            Exists = Directory.Exists(avdHome),
            Kind = ExternalCacheKind.Android,
            CleanupCommand = "avdmanager delete avd -n <name>",
        });

        // ---- Xcode (macOS only) ----
        if (isMac)
        {
            var archives = Path.Combine(home, "Library", "Developer", "Xcode", "Archives");
            caches.Add(new ExternalCache
            {
                Name = "Xcode archives",
                Description = "Archived iOS / macOS app builds (.xcarchive)",
                Path = archives,
                Exists = Directory.Exists(archives),
                Kind = ExternalCacheKind.Xcode,
                CleanupCommand = "rm -rf ~/Library/Developer/Xcode/Archives/*",
            });

            var derived = Path.Combine(home, "Library", "Developer", "Xcode", "DerivedData");
            caches.Add(new ExternalCache
            {
                Name = "Xcode DerivedData",
                Description = "Build intermediates and indexes from Xcode",
                Path = derived,
                Exists = Directory.Exists(derived),
                Kind = ExternalCacheKind.Xcode,
                CleanupCommand = "rm -rf ~/Library/Developer/Xcode/DerivedData/*",
                ClearPath = derived,
                ClearConsequence = "Xcode rebuilds its intermediates and indexes on the next build.",
            });

            var simulators = Path.Combine(home, "Library", "Developer", "CoreSimulator", "Devices");
            caches.Add(new ExternalCache
            {
                Name = "iOS simulators",
                Description = "Simulator device images and data",
                Path = simulators,
                Exists = Directory.Exists(simulators),
                Kind = ExternalCacheKind.Xcode,
                CleanupCommand = "xcrun simctl delete unavailable",
            });
        }

        return caches;
    }
}
