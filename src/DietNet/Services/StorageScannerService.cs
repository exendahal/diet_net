using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

/// <summary>
/// Computes disk usage under the dotnet root. Top-level categories are scanned in
/// parallel; the large <c>packs</c> folder is broken down per pack and per version
/// (FR-2.1, FR-2.2). Progress is reported incrementally and the whole operation is
/// cancellable (FR-2.3, NFR-1).
/// </summary>
public sealed class StorageScannerService : IStorageScannerService
{
    // Top-level folders we care about, with the category used for iconography.
    private static readonly (string Folder, StorageCategory Category)[] KnownCategories =
    {
        ("packs", StorageCategory.Packs),
        ("sdk", StorageCategory.Sdk),
        ("shared", StorageCategory.Shared),
        ("sdk-manifests", StorageCategory.Manifests),
        ("template-packs", StorageCategory.Templates),
        ("metadata", StorageCategory.Metadata),
        ("library-packs", StorageCategory.LibraryPacks),
    };

    public Task<ScanResult> ScanAsync(
        string rootPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Scan(rootPath, progress, cancellationToken), cancellationToken);
    }

    public Task<long> MeasureDirectorySizeAsync(string path, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(path))
                return 0L;
            return MeasureDirectory(path, new ProgressCounter(null), cancellationToken).Bytes;
        }, cancellationToken);
    }

    private static ScanResult Scan(
        string rootPath,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var counter = new ProgressCounter(progress);
        var categories = new ConcurrentBag<StorageNode>();

        var parallelOptions = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount),
        };

        Parallel.ForEach(KnownCategories, parallelOptions, entry =>
        {
            var dir = Path.Combine(rootPath, entry.Folder);
            if (!Directory.Exists(dir))
                return;

            var node = entry.Category == StorageCategory.Packs
                ? BuildPacksNode(dir, counter, cancellationToken)
                : BuildLeafCategoryNode(dir, entry.Folder, entry.Category, counter, cancellationToken);

            categories.Add(node);
        });

        var ordered = categories
            .OrderByDescending(c => c.SizeBytes)
            .ToList();

        return new ScanResult
        {
            RootPath = rootPath,
            Categories = ordered,
            TotalBytes = ordered.Sum(c => c.SizeBytes),
            UnmeasuredBytes = ordered.Sum(c => c.UnmeasuredBytes),
            TotalFiles = ordered.Sum(c => c.FileCount),
        };
    }

    /// <summary>packs → one child per pack folder → one grandchild per version subfolder.</summary>
    private static StorageNode BuildPacksNode(
        string packsDir,
        ProgressCounter counter,
        CancellationToken cancellationToken)
    {
        var root = new StorageNode
        {
            Name = "packs",
            Path = packsDir,
            Category = StorageCategory.Packs,
        };

        var packDirs = SafeGetDirectories(packsDir);
        var children = new ConcurrentBag<StorageNode>();

        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount),
        };

        Parallel.ForEach(packDirs, options, packDir =>
        {
            var packNode = new StorageNode
            {
                Name = Path.GetFileName(packDir),
                Path = packDir,
                Category = StorageCategory.Packs,
            };

            foreach (var versionDir in SafeGetDirectories(packDir))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stats = MeasureDirectory(versionDir, counter, cancellationToken);
                var versionNode = new StorageNode
                {
                    Name = Path.GetFileName(versionDir),
                    Path = versionDir,
                    Category = StorageCategory.Packs,
                    SizeBytes = stats.Bytes,
                    UnmeasuredBytes = stats.InaccessibleBytes,
                    FileCount = stats.Files,
                };
                packNode.Children.Add(versionNode);
            }

            // Files that live directly in the pack folder (no version subfolder).
            var looseStats = MeasureFilesInDirectory(packDir, counter);
            packNode.SizeBytes = packNode.Children.Sum(c => c.SizeBytes) + looseStats.Bytes;
            packNode.UnmeasuredBytes = packNode.Children.Sum(c => c.UnmeasuredBytes);
            packNode.FileCount = packNode.Children.Sum(c => c.FileCount) + looseStats.Files;

            packNode.Children.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
            children.Add(packNode);
        });

        foreach (var child in children.OrderByDescending(c => c.SizeBytes))
            root.Children.Add(child);

        root.SizeBytes = root.Children.Sum(c => c.SizeBytes);
        root.UnmeasuredBytes = root.Children.Sum(c => c.UnmeasuredBytes);
        root.FileCount = root.Children.Sum(c => c.FileCount);
        return root;
    }

    /// <summary>A category whose children are its immediate subfolders (sdk, shared, …).</summary>
    private static StorageNode BuildLeafCategoryNode(
        string dir,
        string name,
        StorageCategory category,
        ProgressCounter counter,
        CancellationToken cancellationToken)
    {
        var node = new StorageNode { Name = name, Path = dir, Category = category };

        foreach (var childDir in SafeGetDirectories(dir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stats = MeasureDirectory(childDir, counter, cancellationToken);
            node.Children.Add(new StorageNode
            {
                Name = Path.GetFileName(childDir),
                Path = childDir,
                Category = category,
                SizeBytes = stats.Bytes,
                UnmeasuredBytes = stats.InaccessibleBytes,
                FileCount = stats.Files,
            });
        }

        var looseStats = MeasureFilesInDirectory(dir, counter);
        node.SizeBytes = node.Children.Sum(c => c.SizeBytes) + looseStats.Bytes;
        node.UnmeasuredBytes = node.Children.Sum(c => c.UnmeasuredBytes);
        node.FileCount = node.Children.Sum(c => c.FileCount) + looseStats.Files;
        node.Children.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
        return node;
    }

    /// <summary>Recursively sum sizes under a directory, tolerating permission errors (FR-2.8).</summary>
    private static DirStats MeasureDirectory(
        string root,
        ProgressCounter counter,
        CancellationToken cancellationToken)
    {
        long bytes = 0;
        long inaccessible = 0;
        int files = 0;

        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = stack.Pop();

            try
            {
                foreach (var sub in new DirectoryInfo(current).EnumerateDirectories())
                {
                    // Never follow symlinks / junctions. The .NET SDK ships symlinked
                    // directories (notably under Sdks/Microsoft.NET.Sdk.Publish on
                    // macOS); a link that resolves back up the tree would otherwise
                    // send this walk into an infinite loop, and following any link
                    // double-counts the target's bytes. Attributes come from the
                    // enumeration, so this costs no extra syscall.
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    stack.Push(sub.FullName);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                inaccessible++;
                continue;
            }

            try
            {
                foreach (var info in new DirectoryInfo(current).EnumerateFiles())
                {
                    // Skip symlinked files — count the link's target where it actually
                    // lives, not through every link that points at it.
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    try
                    {
                        bytes += info.Length;
                        files++;
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                    {
                        inaccessible++;
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                inaccessible++;
            }

            counter.Report(current, bytes, files);
        }

        return new DirStats(bytes, files, inaccessible);
    }

    /// <summary>Sum only the files directly in <paramref name="dir"/> (non-recursive).</summary>
    private static DirStats MeasureFilesInDirectory(string dir, ProgressCounter counter)
    {
        long bytes = 0;
        int files = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.Exists)
                    {
                        bytes += info.Length;
                        files++;
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    // Skip.
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Skip.
        }

        return new DirStats(bytes, files, 0);
    }

    private static string[] SafeGetDirectories(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    private readonly record struct DirStats(long Bytes, int Files, long InaccessibleBytes);

    /// <summary>
    /// Throttled progress reporter shared across parallel workers. Called once per
    /// directory visited; emits a <see cref="ScanProgress"/> at most every 200
    /// directories so the UI thread stays quiet (NFR-1). Authoritative totals are
    /// recomputed from the node tree when the scan completes.
    /// </summary>
    private sealed class ProgressCounter(IProgress<ScanProgress>? progress)
    {
        private long _BytesSeen;
        private int _FilesSeen;
        private int _DirsSinceReport;

        public void Report(string path, long bytesInSubtree, int filesInSubtree)
        {
            if (progress is null)
                return;

            Interlocked.Exchange(ref _BytesSeen, bytesInSubtree);
            Interlocked.Exchange(ref _FilesSeen, filesInSubtree);

            if (Interlocked.Increment(ref _DirsSinceReport) < 200)
                return;

            Interlocked.Exchange(ref _DirsSinceReport, 0);
            progress.Report(new ScanProgress(
                path,
                Interlocked.Read(ref _BytesSeen),
                Volatile.Read(ref _FilesSeen)));
        }
    }
}
