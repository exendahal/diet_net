using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Checks GitHub Releases for a newer DietNet build and downloads the asset for the
/// running platform. All network access is user-initiated (FR: manual update check);
/// scanning and cleanup never touch the network.
/// </summary>
public sealed class UpdateService : IUpdateService
{
    private const string Owner = "exendahal";
    private const string Repo = "DietNet";
    private const string LatestReleaseUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";

    // GitHub rejects API requests without a User-Agent. A single shared client avoids
    // socket exhaustion across repeated checks.
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("DietNet", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string currentVersion, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return UpdateCheckResult.Fail(
                    $"GitHub returned {(int)response.StatusCode} while checking for updates.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;

            // Draft/prerelease "latest" is filtered by GitHub already, but guard anyway.
            if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())
                return UpdateCheckResult.UpToDate;

            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(tag))
                return UpdateCheckResult.Fail("No release tag was found on GitHub.");

            var latest = NormalizeVersion(tag);
            var current = NormalizeVersion(currentVersion);
            if (!IsNewer(latest, current))
                return UpdateCheckResult.UpToDate;

            var releaseUrl = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

            var asset = SelectAssetForPlatform(root);
            if (asset is null)
            {
                return UpdateCheckResult.Fail(
                    $"DietNet {tag} is available, but no download was found for this platform " +
                    $"({PlatformToken()}). Visit the releases page to download manually.");
            }

            return UpdateCheckResult.Available(new UpdateInfo
            {
                Version = latest,
                TagName = tag,
                ReleaseNotes = notes.Trim(),
                ReleaseUrl = string.IsNullOrWhiteSpace(releaseUrl)
                    ? $"https://github.com/{Owner}/{Repo}/releases/latest"
                    : releaseUrl,
                DownloadUrl = asset.Value.url,
                AssetName = asset.Value.name,
                AssetSizeBytes = asset.Value.size,
            });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return UpdateCheckResult.Fail($"Couldn't reach GitHub: {ex.Message}");
        }
    }

    public async Task<string> DownloadAsync(
        UpdateInfo update, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var targetDir = ResolveDownloadDirectory();
        Directory.CreateDirectory(targetDir);
        var targetPath = Path.Combine(targetDir, update.AssetName);

        using var response = await Http.GetAsync(
            update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);

        // Write to a temp file first so a cancelled/failed download never leaves a
        // half-written zip that looks complete.
        var tempPath = targetPath + ".part";
        await using (var dest = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await dest.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                readTotal += read;
                if (total > 0)
                    progress?.Report(Math.Clamp((double)readTotal / total, 0, 1));
            }
        }

        if (File.Exists(targetPath))
            File.Delete(targetPath);
        File.Move(tempPath, targetPath);
        progress?.Report(1);
        return targetPath;
    }

    // ---- Platform / asset matching --------------------------------------

    /// <summary>
    /// Token matching the CI matrix / asset naming, e.g. "windows-x64", "macos-arm64",
    /// "linux-x64". Assets are published as "DietNet-{token}-{version}.zip".
    /// </summary>
    private static string PlatformToken()
    {
        string os =
            OperatingSystem.IsWindows() ? "windows" :
            OperatingSystem.IsMacOS() ? "macos" :
            "linux";

        string arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            _ => "x64",
        };

        return $"{os}-{arch}";
    }

    private static (string url, string name, long size)? SelectAssetForPlatform(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        var token = PlatformToken();

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (name.Contains(token, StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
                if (!string.IsNullOrWhiteSpace(url))
                    return (url, name, size);
            }
        }

        return null;
    }

    private static string ResolveDownloadDirectory()
    {
        // Prefer the user's Downloads folder; fall back to temp when it can't be resolved.
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile))
        {
            var downloads = Path.Combine(profile, "Downloads");
            if (Directory.Exists(downloads))
                return downloads;
        }
        return Path.Combine(Path.GetTempPath(), "DietNet");
    }

    // ---- Version comparison ---------------------------------------------

    /// <summary>Strip a leading 'v' and any pre-release/build suffix, leaving the numeric core.</summary>
    private static string NormalizeVersion(string raw)
    {
        var v = raw.Trim();
        if (v.StartsWith('v') || v.StartsWith('V'))
            v = v[1..];
        // Drop "-preview" / "+build" metadata for numeric comparison.
        var cut = v.IndexOfAny(['-', '+']);
        if (cut >= 0)
            v = v[..cut];
        return v;
    }

    private static bool IsNewer(string latest, string current)
    {
        if (Version.TryParse(Pad(latest), out var l) && Version.TryParse(Pad(current), out var c))
            return l > c;
        // If either won't parse, only treat as newer when the strings genuinely differ.
        return !string.Equals(latest, current, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Version.TryParse needs at least major.minor; pad "1" -> "1.0".</summary>
    private static string Pad(string v)
    {
        var dots = v.Count(ch => ch == '.');
        return dots switch
        {
            0 => v + ".0",
            _ => v,
        };
    }
}
