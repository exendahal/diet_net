using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Discovers developer caches that sit outside the dotnet root and measures their
/// size. NuGet's global-packages cache can be cleared in-app via the official
/// <c>dotnet nuget locals</c> command (still CLI-only, honouring NFR-2); Android and
/// Xcode are informational with copyable commands.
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
            SupportsInAppClear = true,
            ClearArguments = "nuget locals global-packages --clear",
        });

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
            SupportsInAppClear = false,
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
            SupportsInAppClear = false,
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
                SupportsInAppClear = false,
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
                SupportsInAppClear = false,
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
                SupportsInAppClear = false,
            });
        }

        return caches;
    }
}
