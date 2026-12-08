using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DietNet.Models;
using DietNet.Services;

namespace DietNet.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly IDotnetLocatorService _Locator;
    private readonly IStorageScannerService _Scanner;
    private readonly IDotnetCliService _Cli;
    private readonly IElevationService _Elevation;
    private readonly IDialogService _Dialogs;
    private readonly IExternalCacheService _Caches;
    private readonly IUpdateService _Updates;
    private readonly ISdkUninstallService _SdkUninstall;

    private DotnetInstallation? _Installation;
    private ScanResult? _LastScan;
    private CancellationTokenSource? _ScanCts;
    private UpdateInfo? _AvailableUpdate;

    public MainViewModel(
        IDotnetLocatorService locator,
        IStorageScannerService scanner,
        IDotnetCliService cli,
        IElevationService elevation,
        IDialogService dialogs,
        IExternalCacheService caches,
        IUpdateService updates,
        ISdkUninstallService sdkUninstall)
    {
        _Locator = locator;
        _Scanner = scanner;
        _Cli = cli;
        _Elevation = elevation;
        _Dialogs = dialogs;
        _Caches = caches;
        _Updates = updates;
        _SdkUninstall = sdkUninstall;
    }

    // ---- Installation state ----------------------------------------------

    [ObservableProperty] private bool _HasInstallation;
    [ObservableProperty] private string _RootPath = string.Empty;
    [ObservableProperty] private string _InstallationSource = string.Empty;
    [ObservableProperty] private string _SdkSummary = string.Empty;
    [ObservableProperty] private string _RuntimeSummary = string.Empty;
    [ObservableProperty] private string _NoInstallationMessage =
        "Locating your .NET installation…";

    // ---- Scan state ------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanOrphanedCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeepCleanCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearAllCachesCommand))]
    private bool _IsScanning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanOrphanedCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeepCleanCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearAllCachesCommand))]
    private bool _IsCleaning;

    public bool IsBusy => IsScanning || IsCleaning;

    [ObservableProperty] private string _ScanStatus = string.Empty;
    [ObservableProperty] private bool _HasScanned;
    [ObservableProperty] private long _TotalBytes;
    [ObservableProperty] private string _TotalSizeDisplay = "—";
    [ObservableProperty] private string _TotalSizeUnit = string.Empty;
    [ObservableProperty] private string _FileCountDisplay = string.Empty;
    [ObservableProperty] private string _UnmeasuredNotice = string.Empty;
    [ObservableProperty] private bool _HasUnmeasured;

    // ---- Filter / sort ---------------------------------------------------

    [ObservableProperty] private string _FilterText = string.Empty;
    [ObservableProperty] private bool _SortDescending = true;

    partial void OnFilterTextChanged(string value) => RebuildTree();
    partial void OnSortDescendingChanged(bool value) => RebuildTree();

    // ---- Collections -----------------------------------------------------

    public ObservableCollection<StorageItemViewModel> Categories { get; } = [];
    public ObservableCollection<WorkloadItemViewModel> Workloads { get; } = [];
    public ObservableCollection<LogEntry> Log { get; } = [];
    public ObservableCollection<SdkItemViewModel> Sdks { get; } = [];
    public ObservableCollection<RuntimeInfo> RuntimeVersions { get; } = [];
    public ObservableCollection<ExternalCacheViewModel> DeveloperCaches { get; } = [];

    [ObservableProperty] private bool _HasCaches;
    [ObservableProperty] private string _CachesStatus = string.Empty;

    // Combined footprint DietNet is aware of: dotnet root + external dev caches.
    private long _CachesTotalBytes;
    [ObservableProperty] private bool _HasCombinedTotal;
    [ObservableProperty] private string _CombinedTotalDisplay = string.Empty;

    [ObservableProperty] private bool _HasWorkloads;
    [ObservableProperty] private string _WorkloadStatus = string.Empty;

    // ---- Log panel -------------------------------------------------------

    [ObservableProperty] private bool _IsLogVisible;
    [ObservableProperty] private bool _HasLog;

    // ---- App metadata ----------------------------------------------------

    /// <summary>Version string (e.g. "v1.0.0") read from the assembly / csproj.</summary>
    public string AppVersion { get; } = ResolveAppVersion();

    private static string ResolveAppVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        // Prefer the informational version (honours any suffix), fall back to the
        // assembly version, then default to 1.0.0.
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            // Strip any build metadata (e.g. "+abc123") for a clean display.
            var clean = informational.Split('+')[0];
            return $"v{clean}";
        }

        var version = assembly.GetName().Version;
        return version is null ? "v1.0.0" : $"v{version.Major}.{version.Minor}.{version.Build}";
    }

    // ---- Updates ---------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadUpdateCommand))]
    private bool _IsCheckingUpdate;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadUpdateCommand))]
    private bool _IsDownloadingUpdate;

    /// <summary>Controls the "update available" banner.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadUpdateCommand))]
    private bool _UpdateAvailable;
    [ObservableProperty] private string _UpdateHeadline = string.Empty;
    [ObservableProperty] private string _UpdateSubtext = string.Empty;
    [ObservableProperty] private string _UpdateReleaseNotes = string.Empty;
    [ObservableProperty] private bool _HasReleaseNotes;
    [ObservableProperty] private bool _ShowReleaseNotes;

    /// <summary>Short status shown next to the "Check for updates" control in the footer.</summary>
    [ObservableProperty] private string _UpdateStatus = string.Empty;

    [ObservableProperty] private double _DownloadProgress;
    [ObservableProperty] private string _DownloadProgressText = string.Empty;
    [ObservableProperty] private bool _UpdateDownloaded;

    private string? _DownloadedPath;

    private bool CanCheckUpdate => !IsCheckingUpdate && !IsDownloadingUpdate;

    [RelayCommand(CanExecute = nameof(CanCheckUpdate))]
    private async Task CheckForUpdatesAsync()
    {
        IsCheckingUpdate = true;
        UpdateStatus = "Checking for updates…";
        try
        {
            var result = await _Updates.CheckForUpdateAsync(AppVersion);
            switch (result.Status)
            {
                case UpdateCheckStatus.UpdateAvailable when result.Update is { } update:
                    _AvailableUpdate = update;
                    UpdateHeadline = $"DietNet {update.TagName} is available";
                    UpdateSubtext = $"You're on {AppVersion}. Download the update below, then unzip and replace your current DietNet.";
                    UpdateReleaseNotes = update.ReleaseNotes;
                    HasReleaseNotes = !string.IsNullOrWhiteSpace(update.ReleaseNotes);
                    ShowReleaseNotes = false;
                    UpdateDownloaded = false;
                    DownloadProgress = 0;
                    DownloadProgressText = string.Empty;
                    UpdateAvailable = true;
                    UpdateStatus = $"Update available: {update.TagName}";
                    AppendLog($"Update available: DietNet {update.TagName}.", LogKind.Info);
                    break;

                case UpdateCheckStatus.UpToDate:
                    UpdateAvailable = false;
                    UpdateStatus = "You're on the latest version.";
                    AppendLog($"You're on the latest version ({AppVersion}).", LogKind.Success);
                    break;

                default:
                    UpdateStatus = "Update check failed.";
                    AppendLog($"Update check failed: {result.Message}", LogKind.Error);
                    await _Dialogs.ShowMessageAsync("Update check failed", result.Message, isError: true);
                    break;
            }
        }
        catch (Exception ex)
        {
            UpdateStatus = "Update check failed.";
            AppendLog($"Update check failed: {ex.Message}", LogKind.Error);
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private bool CanDownloadUpdate => UpdateAvailable && !IsDownloadingUpdate && !IsCheckingUpdate;

    [RelayCommand(CanExecute = nameof(CanDownloadUpdate))]
    private async Task DownloadUpdateAsync()
    {
        if (_AvailableUpdate is null)
            return;

        IsDownloadingUpdate = true;
        UpdateDownloaded = false;
        DownloadProgress = 0;
        DownloadProgressText = "0%";
        UpdateStatus = $"Downloading {_AvailableUpdate.TagName}…";
        AppendLog($"Downloading {_AvailableUpdate.AssetName}…", LogKind.Info);

        var progress = new Progress<double>(p =>
        {
            DownloadProgress = p;
            DownloadProgressText = $"{p * 100:0}%";
        });

        try
        {
            _DownloadedPath = await _Updates.DownloadAsync(_AvailableUpdate, progress);
            UpdateDownloaded = true;
            UpdateStatus = "Download complete.";
            AppendLog($"Downloaded to {_DownloadedPath}", LogKind.Success);
            await _Dialogs.ShowMessageAsync(
                "Download complete",
                $"Saved {_AvailableUpdate.AssetName} to:\n{_DownloadedPath}\n\nUnzip it and replace your current DietNet to finish updating.");
        }
        catch (Exception ex)
        {
            UpdateStatus = "Download failed.";
            AppendLog($"Download failed: {ex.Message}", LogKind.Error);
            await _Dialogs.ShowMessageAsync("Download failed", ex.Message, isError: true);
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void ToggleReleaseNotes() => ShowReleaseNotes = !ShowReleaseNotes;

    [RelayCommand]
    private async Task ViewReleasePageAsync()
    {
        if (_AvailableUpdate is not null)
            await _Dialogs.OpenUrlAsync(_AvailableUpdate.ReleaseUrl);
    }

    [RelayCommand]
    private async Task RevealDownloadAsync()
    {
        if (!string.IsNullOrWhiteSpace(_DownloadedPath))
            await _Dialogs.RevealInFileManagerAsync(_DownloadedPath);
    }

    [RelayCommand]
    private void DismissUpdate()
    {
        UpdateAvailable = false;
        ShowReleaseNotes = false;
    }

    // ---------------------------------------------------------------------
    //  Initialization
    // ---------------------------------------------------------------------

    public async Task InitializeAsync()
    {
        var installation = await _Locator.LocateAsync();
        if (installation is null)
        {
            HasInstallation = false;
            NoInstallationMessage =
                "No .NET installation was found automatically. Use \"Browse…\" to point DietNet at your dotnet root.";
            AppendLog("No .NET installation detected. Browse to a dotnet root to continue.", LogKind.Info);
            return;
        }

        ApplyInstallation(installation);
        await RescanAsync();
    }

    private void ApplyInstallation(DotnetInstallation installation)
    {
        _Installation = installation;
        HasInstallation = true;
        RootPath = installation.RootPath;
        InstallationSource = installation.Source;
        SdkSummary = installation.Sdks.Count switch
        {
            0 => "No SDKs found",
            1 => $"1 SDK · {installation.Sdks[^1].Version}",
            _ => $"{installation.Sdks.Count} SDKs · latest {installation.Sdks[^1].Version}",
        };
        RuntimeSummary = installation.Runtimes.Count switch
        {
            0 => "No runtimes found",
            1 => "1 runtime",
            _ => $"{installation.Runtimes.Count} runtimes",
        };

        Sdks.Clear();
        foreach (var sdk in installation.Sdks)
            Sdks.Add(new SdkItemViewModel(sdk, UninstallSdkCommand));

        RuntimeVersions.Clear();
        foreach (var runtime in installation.Runtimes)
            RuntimeVersions.Add(runtime);
    }

    // ---------------------------------------------------------------------
    //  Commands: locate / scan
    // ---------------------------------------------------------------------

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var picked = await _Dialogs.PickFolderAsync("Select your .NET installation root");
        if (string.IsNullOrWhiteSpace(picked))
            return;

        var installation = await _Locator.LoadFromPathAsync(picked);
        if (installation is null)
        {
            await _Dialogs.ShowMessageAsync(
                "Not a .NET root",
                $"'{picked}' doesn't look like a .NET installation. Expected to find a dotnet host or one of the sdk/shared/packs folders.",
                isError: true);
            return;
        }

        ApplyInstallation(installation);
        AppendLog($"Switched dotnet root to {installation.RootPath}", LogKind.Info);
        await RescanAsync();
    }

    private bool CanScan => HasInstallation && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task RescanAsync()
    {
        if (_Installation is null)
            return;

        _ScanCts = new CancellationTokenSource();
        IsScanning = true;
        ScanStatus = "Preparing scan…";

        var progress = new Progress<ScanProgress>(p =>
        {
            ScanStatus = $"Scanning… {p.FilesSoFar:N0} files · {TrimPath(p.CurrentPath)}";
        });

        try
        {
            // Storage scan, workload listing and external caches all run concurrently —
            // every one of them is read-only.
            var scanTask = _Scanner.ScanAsync(_Installation.RootPath, progress, _ScanCts.Token);
            var workloadTask = _Cli.ListWorkloadsAsync(_Installation.RootPath, _ScanCts.Token);
            var cacheTask = _Caches.ScanAsync(_ScanCts.Token);

            await Task.WhenAll(scanTask, workloadTask, cacheTask);

            var previousTotal = _LastScan?.TotalBytes;
            _LastScan = await scanTask;
            ApplyScanResult(_LastScan);
            ApplyWorkloads(await workloadTask);
            CorrelateWorkloadSizes();
            CorrelateSdkSizes();
            ApplyCaches(await cacheTask);

            HasScanned = true;
            ScanStatus = $"Scanned {_LastScan.TotalFiles:N0} files in {Categories.Count} categories.";

            if (previousTotal is { } before && before != _LastScan.TotalBytes)
            {
                var delta = before - _LastScan.TotalBytes;
                if (delta > 0)
                    AppendLog($"Reclaimed {ByteSize.Format(delta)} since last scan.", LogKind.Success);
            }
        }
        catch (OperationCanceledException)
        {
            ScanStatus = "Scan cancelled.";
            AppendLog("Scan cancelled by user.", LogKind.Info);
        }
        catch (Exception ex)
        {
            ScanStatus = "Scan failed.";
            AppendLog($"Scan failed: {ex.Message}", LogKind.Error);
            await _Dialogs.ShowMessageAsync("Scan failed", ex.Message, isError: true);
        }
        finally
        {
            IsScanning = false;
            _ScanCts?.Dispose();
            _ScanCts = null;
        }
    }

    [RelayCommand]
    private void CancelScan() => _ScanCts?.Cancel();

    private void ApplyScanResult(ScanResult result)
    {
        TotalBytes = result.TotalBytes;
        var formatted = ByteSize.Format(result.TotalBytes);
        var parts = formatted.Split(' ');
        TotalSizeDisplay = parts[0];
        TotalSizeUnit = parts.Length > 1 ? parts[1] : string.Empty;
        FileCountDisplay = $"{result.TotalFiles:N0} files across {result.Categories.Count} categories";

        HasUnmeasured = result.UnmeasuredBytes > 0;
        UnmeasuredNotice = HasUnmeasured
            ? "Some files were skipped due to permissions."
            : string.Empty;

        UpdateCombinedTotal();
        RebuildTree();
    }

    /// <summary>Combined footprint = dotnet root total + external developer caches.</summary>
    private void UpdateCombinedTotal()
    {
        var combined = TotalBytes + _CachesTotalBytes;
        CombinedTotalDisplay = $"{ByteSize.Format(combined)} incl. developer caches";
        // Only meaningful once caches have been measured and add to the picture.
        HasCombinedTotal = _CachesTotalBytes > 0 && TotalBytes > 0;
    }

    /// <summary>Rebuild the category tree applying the current filter and sort.</summary>
    private void RebuildTree()
    {
        Categories.Clear();
        if (_LastScan is null)
            return;

        var maxCategory = _LastScan.Categories.Count > 0
            ? _LastScan.Categories.Max(c => c.SizeBytes)
            : 0;

        var filter = FilterText?.Trim() ?? string.Empty;

        var categories = SortNodes(_LastScan.Categories);
        foreach (var category in categories)
        {
            var matchingChildren = FilterAndSortChildren(category, filter);

            // Keep a category if it matches by name or has any matching descendant.
            var categoryMatches = filter.Length == 0
                || category.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || matchingChildren.Count > 0;

            if (!categoryMatches)
                continue;

            var categoryVm = new StorageItemViewModel(category, maxCategory);
            if (matchingChildren.Count > 0)
            {
                var maxChild = matchingChildren.Max(c => c.SizeBytes);
                categoryVm.AddChildren(matchingChildren.Select(child =>
                {
                    var childVm = new StorageItemViewModel(child, maxChild);
                    var grandKids = SortNodes(child.Children);
                    if (grandKids.Count > 0)
                    {
                        var maxGrand = grandKids.Max(g => g.SizeBytes);
                        childVm.AddChildren(grandKids.Select(g => new StorageItemViewModel(g, maxGrand)));
                    }
                    return childVm;
                }));
            }

            Categories.Add(categoryVm);
        }
    }

    private List<StorageNode> FilterAndSortChildren(StorageNode category, string filter)
    {
        IEnumerable<StorageNode> children = category.Children;
        if (filter.Length > 0)
        {
            children = children.Where(c =>
                c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || c.Children.Any(g => g.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)));
        }
        return SortNodes(children);
    }

    private List<StorageNode> SortNodes(IEnumerable<StorageNode> nodes) =>
        (SortDescending
            ? nodes.OrderByDescending(n => n.SizeBytes)
            : nodes.OrderBy(n => n.SizeBytes)).ToList();

    // ---------------------------------------------------------------------
    //  Workloads
    // ---------------------------------------------------------------------

    private void ApplyWorkloads(IReadOnlyList<WorkloadInfo> workloads)
    {
        Workloads.Clear();
        foreach (var workload in workloads)
            Workloads.Add(new WorkloadItemViewModel(workload, UninstallWorkloadCommand));

        HasWorkloads = Workloads.Count > 0;
        WorkloadStatus = Workloads.Count switch
        {
            0 => "No workloads installed.",
            1 => "1 workload installed.",
            _ => $"{Workloads.Count} workloads installed.",
        };
    }

    /// <summary>
    /// Best-effort correlation of workloads to pack disk usage (FR-3.2). Matches
    /// packs whose folder name contains a keyword derived from the workload id.
    /// </summary>
    private void CorrelateWorkloadSizes()
    {
        if (_LastScan is null || Workloads.Count == 0)
            return;

        var packsNode = _LastScan.Categories.FirstOrDefault(c => c.Category == StorageCategory.Packs);
        if (packsNode is null)
            return;

        foreach (var workload in Workloads)
        {
            var keywords = DeriveKeywords(workload.Id);
            long total = 0;
            foreach (var pack in packsNode.Children)
            {
                if (keywords.Any(k => pack.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                    total += pack.SizeBytes;
            }

            if (total > 0)
            {
                workload.HasEstimate = true;
                workload.EstimatedSizeDisplay = $"≈ {ByteSize.Format(total)}";
            }
        }
    }

    /// <summary>Attach each SDK's on-disk size from the "sdk" category of the last scan.</summary>
    private void CorrelateSdkSizes()
    {
        if (_LastScan is null || Sdks.Count == 0)
            return;

        var sdkNode = _LastScan.Categories.FirstOrDefault(c => c.Category == StorageCategory.Sdk);
        if (sdkNode is null)
            return;

        foreach (var sdk in Sdks)
        {
            var match = sdkNode.Children.FirstOrDefault(child =>
                string.Equals(child.Name, sdk.Version, StringComparison.OrdinalIgnoreCase));
            if (match is not null && match.SizeBytes > 0)
            {
                sdk.HasSize = true;
                sdk.SizeDisplay = ByteSize.Format(match.SizeBytes);
            }
        }
    }

    // ---------------------------------------------------------------------
    //  SDK uninstall (via the official dotnet-core-uninstall tool)
    // ---------------------------------------------------------------------

    [RelayCommand]
    private async Task UninstallSdkAsync(SdkItemViewModel? sdk)
    {
        if (sdk is null || IsBusy)
            return;

        var plan = _SdkUninstall.PlanUninstall(sdk.Version);

        // No supported in-app path (tool missing, or Linux) → show the command and
        // guidance with a "Copy command" button so the user can run it themselves.
        if (!plan.CanRunInApp)
        {
            var copy = await _Dialogs.ConfirmAsync(new ConfirmRequest
            {
                Title = $"Uninstall SDK {sdk.Version}",
                Message = plan.Guidance,
                CommandText = plan.CommandText,
                ConfirmLabel = "Copy command",
                CancelLabel = "Close",
                IsDestructive = false,
            });

            if (copy)
            {
                await _Dialogs.CopyToClipboardAsync(plan.CommandText);
                AppendLog($"Copied to clipboard: {plan.CommandText}", LogKind.Success);
            }
            else
            {
                AppendLog($"SDK {sdk.Version}: uninstall must be run manually — {plan.CommandText}", LogKind.Info);
            }
            return;
        }

        var confirmed = await _Dialogs.ConfirmAsync(new ConfirmRequest
        {
            Title = $"Uninstall SDK {sdk.Version}",
            Message = "DietNet will run Microsoft's official .NET Uninstall Tool:",
            CommandText = plan.CommandText,
            Consequence =
                "This permanently removes the SDK from your machine. Projects that target it will need a " +
                "different SDK (or a global.json update). You'll be asked to approve an elevation prompt.",
            ConfirmLabel = "Uninstall",
            IsDestructive = true,
        });

        if (!confirmed)
        {
            AppendLog($"Cancelled: {plan.CommandText}", LogKind.Info);
            return;
        }

        IsCleaning = true;
        IsLogVisible = true;
        AppendLog($"$ {plan.CommandText}", LogKind.Info);

        try
        {
            // The tool always requires administrative rights, so run it elevated
            // regardless of whether the dotnet root itself is user-writable.
            var result = await _Elevation.RunElevatedAsync(
                plan.ToolPath!, plan.ToolArguments,
                onOutput: line => PostLog(line, LogKind.Output),
                onError: line => PostLog(line, LogKind.Error));

            if (result.Success)
            {
                AppendLog($"SDK {sdk.Version} uninstalled.", LogKind.Success);
            }
            else
            {
                AppendLog($"Uninstall exited with code {result.ExitCode}.", LogKind.Error);
                await _Dialogs.ShowMessageAsync(
                    "Uninstall failed",
                    string.IsNullOrWhiteSpace(result.StandardError)
                        ? $"The uninstall tool exited with code {result.ExitCode}. The SDK may be kept because " +
                          "it's required by Visual Studio or another SDK."
                        : result.StandardError.Trim(),
                    isError: true);
            }
        }
        catch (ElevationDeclinedException ex)
        {
            AppendLog(ex.Message, LogKind.Info);
        }
        catch (Exception ex)
        {
            AppendLog($"Error: {ex.Message}", LogKind.Error);
            await _Dialogs.ShowMessageAsync("Uninstall failed", ex.Message, isError: true);
        }
        finally
        {
            IsCleaning = false;
        }

        // Reload the installation (the SDK list changed) and re-scan for reclaimed space.
        if (_Installation is not null)
        {
            var reloaded = await _Locator.LoadFromPathAsync(_Installation.RootPath);
            if (reloaded is not null)
                ApplyInstallation(reloaded);
        }
        await RescanAsync();
    }

    private static IEnumerable<string> DeriveKeywords(string workloadId)
    {
        // e.g. "maui-windows" → maui, windows; "ios" → ios; "wasm-tools" → wasm.
        var tokens = workloadId.Split('-', StringSplitOptions.RemoveEmptyEntries);
        foreach (var token in tokens)
        {
            yield return token switch
            {
                "wasm" => "WebAssembly",
                "tools" => "Sdk",
                "maccatalyst" => "MacCatalyst",
                _ => token,
            };
        }
    }

    // ---------------------------------------------------------------------
    //  Developer caches (FR-6 / v2)
    // ---------------------------------------------------------------------

    private void ApplyCaches(IReadOnlyList<ExternalCache> caches)
    {
        DeveloperCaches.Clear();
        foreach (var cache in caches)
            DeveloperCaches.Add(new ExternalCacheViewModel(cache, CopyCacheCommandCommand, ClearCacheCommand));

        HasCaches = DeveloperCaches.Count > 0;
        _CachesTotalBytes = caches.Sum(c => c.SizeBytes);
        CachesStatus = HasCaches
            ? $"{ByteSize.Format(_CachesTotalBytes)} across {DeveloperCaches.Count} locations"
            : "No developer caches found.";
        UpdateCombinedTotal();
        ClearAllCachesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task CopyCacheCommandAsync(ExternalCacheViewModel? cache)
    {
        if (cache is null)
            return;
        await _Dialogs.CopyToClipboardAsync(cache.CleanupCommand);
        AppendLog($"Copied to clipboard: {cache.CleanupCommand}", LogKind.Info);
    }

    [RelayCommand]
    private async Task ClearCacheAsync(ExternalCacheViewModel? cache)
    {
        if (cache is null || _Installation is null || !cache.SupportsInAppClear || IsBusy)
            return;

        var confirmed = await _Dialogs.ConfirmAsync(new ConfirmRequest
        {
            Title = $"Clear {cache.Name}",
            Message = cache.Cache.ClearPath is null
                ? "DietNet will run the following official command:"
                : "DietNet will delete everything inside this folder:",
            CommandText = cache.Cache.ClearPath ?? cache.CleanupCommand,
            Consequence = cache.Cache.ClearConsequence,
            ConfirmLabel = "Clear cache",
            IsDestructive = true,
        });

        if (!confirmed)
            return;

        IsCleaning = true;
        IsLogVisible = true;
        try
        {
            await ClearCacheCoreAsync(cache.Cache.ClearPath, cache.Cache.ClearArguments);
        }
        finally
        {
            IsCleaning = false;
        }

        await RescanAsync();
    }

    /// <summary>NuGet's own "clear everything" — also covers its temp and plugin caches.</summary>
    private const string _NuGetClearAllArguments = "nuget locals all --clear";

    private bool CanClearAllCaches => !IsBusy && DeveloperCaches.Any(c => c.SupportsInAppClear);

    [RelayCommand(CanExecute = nameof(CanClearAllCaches))]
    private async Task ClearAllCachesAsync()
    {
        if (_Installation is null || IsBusy)
            return;

        var targets = DeveloperCaches.Where(c => c.SupportsInAppClear).ToList();
        if (targets.Count == 0)
            return;

        var folders = targets.Where(c => c.Cache.ClearPath is not null).Select(c => c.Cache.ClearPath!).ToList();
        var clearsNuGet = targets.Any(c => c.Cache.ClearArguments is not null);

        var steps = new List<string>();
        if (clearsNuGet)
            steps.Add($"dotnet {_NuGetClearAllArguments}");
        steps.AddRange(folders.Select(f => $"delete contents of {f}"));

        var confirmed = await _Dialogs.ConfirmAsync(new ConfirmRequest
        {
            Title = "Clear all developer caches",
            Message = $"DietNet will clear {targets.Count} caches " +
                      $"({ByteSize.Format(targets.Sum(c => c.Cache.SizeBytes))}):",
            CommandText = string.Join(Environment.NewLine, steps),
            Consequence =
                "Packages are re-downloaded on the next restore and build tools rebuild their intermediates. " +
                "Installs (Android SDK, emulators, global tools, Xcode archives) and the Android debug keystore are not touched.",
            ConfirmLabel = "Clear all",
            IsDestructive = true,
        });

        if (!confirmed)
            return;

        var before = _CachesTotalBytes;
        var allSucceeded = true;
        IsCleaning = true;
        IsLogVisible = true;
        try
        {
            if (clearsNuGet)
                allSucceeded &= await ClearCacheCoreAsync(null, _NuGetClearAllArguments);
            foreach (var folder in folders)
                allSucceeded &= await ClearCacheCoreAsync(folder, null);
        }
        finally
        {
            IsCleaning = false;
        }

        await RescanAsync();

        var reclaimed = before - _CachesTotalBytes;
        var summary = reclaimed > 0 ? $"Reclaimed {ByteSize.Format(reclaimed)}." : "No measurable space was reclaimed.";
        if (!allSucceeded)
            summary += " Some items were in use and were skipped. Close Visual Studio / IDEs and try again. See the log for details.";
        await _Dialogs.ShowMessageAsync("Caches cleared", summary, isError: !allSucceeded);
    }

    /// <summary>
    /// Clears one cache, either by emptying <paramref name="clearPath"/> or by running
    /// <c>dotnet <paramref name="clearArguments"/></c>. Logs progress; never throws.
    /// </summary>
    /// <returns>True when everything was cleared.</returns>
    private async Task<bool> ClearCacheCoreAsync(string? clearPath, string? clearArguments)
    {
        AppendLog(clearPath is null ? $"$ dotnet {clearArguments}" : $"Deleting contents of {clearPath}", LogKind.Info);
        try
        {
            if (clearPath is not null)
            {
                var failed = await Task.Run(() => ExternalCacheService.DeleteFolderContents(clearPath));
                AppendLog(failed == 0 ? "Cache cleared." : $"Cache cleared; {failed} item(s) in use were skipped.",
                    failed == 0 ? LogKind.Success : LogKind.Error);
                return failed == 0;
            }

            var result = await _Cli.RunAsync(
                _Installation!.RootPath, clearArguments!,
                onOutput: line => PostLog(line, LogKind.Output),
                onError: line => PostLog(line, LogKind.Error));

            AppendLog(result.Success ? "Cache cleared." : $"Exited with code {result.ExitCode}.",
                result.Success ? LogKind.Success : LogKind.Error);
            return result.Success;
        }
        catch (Exception ex)
        {
            AppendLog($"Error: {ex.Message}", LogKind.Error);
            return false;
        }
    }

    // ---------------------------------------------------------------------
    //  Cleanup operations
    // ---------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task CleanOrphanedAsync() => RunCleanupAsync(
        "workload clean",
        "Clean orphaned packs",
        "This runs the official cleanup to remove workload packs left behind by SDK updates. Installed workloads are not affected.");

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task DeepCleanAsync() => RunCleanupAsync(
        "workload clean --all",
        "Deep clean (all packs)",
        "This aggressively removes all workload packs not required by the current SDK band. You may need to re-run 'dotnet workload install' afterwards.");

    [RelayCommand]
    private async Task UninstallWorkloadAsync(WorkloadItemViewModel? workload)
    {
        if (workload is null)
            return;

        await RunCleanupAsync(
            $"workload uninstall {workload.Id}",
            $"Uninstall '{workload.Id}'",
            $"This uninstalls the '{workload.Id}' workload and removes its packs. You can reinstall it later with 'dotnet workload install {workload.Id}'.");
    }

    private async Task RunCleanupAsync(string arguments, string title, string consequence)
    {
        if (_Installation is null || IsBusy)
            return;

        var dotnetExe = _Cli.ResolveDotnetExecutable(_Installation.RootPath);
        var needsElevation = _Elevation.RequiresElevation(_Installation.RootPath);

        var confirmed = await _Dialogs.ConfirmAsync(new ConfirmRequest
        {
            Title = title,
            Message = "DietNet will run the following official .NET command:",
            CommandText = $"dotnet {arguments}",
            Consequence = needsElevation
                ? consequence + "\n\nYour dotnet root is in a protected location, so you'll be asked to approve an elevation prompt."
                : consequence,
            ConfirmLabel = needsElevation ? "Run elevated" : "Run",
            IsDestructive = true,
        });

        if (!confirmed)
        {
            AppendLog($"Cancelled: dotnet {arguments}", LogKind.Info);
            return;
        }

        var before = _LastScan?.TotalBytes;
        IsCleaning = true;
        IsLogVisible = true;
        AppendLog($"$ dotnet {arguments}", LogKind.Info);

        try
        {
            CliResult result;
            if (needsElevation)
            {
                result = await _Elevation.RunElevatedAsync(
                    dotnetExe, arguments,
                    onOutput: line => PostLog(line, LogKind.Output),
                    onError: line => PostLog(line, LogKind.Error));
            }
            else
            {
                result = await _Cli.RunAsync(
                    _Installation.RootPath, arguments,
                    onOutput: line => PostLog(line, LogKind.Output),
                    onError: line => PostLog(line, LogKind.Error));
            }

            if (result.Success)
            {
                AppendLog("Command completed successfully.", LogKind.Success);
            }
            else
            {
                AppendLog($"Command exited with code {result.ExitCode}.", LogKind.Error);
                await _Dialogs.ShowMessageAsync(
                    "Command failed",
                    string.IsNullOrWhiteSpace(result.StandardError)
                        ? $"'dotnet {arguments}' exited with code {result.ExitCode}."
                        : result.StandardError.Trim(),
                    isError: true);
            }
        }
        catch (ElevationDeclinedException ex)
        {
            AppendLog(ex.Message, LogKind.Info);
            var manual = _Elevation.BuildManualElevatedCommand(dotnetExe, arguments);
            AppendLog($"To run manually: {manual}", LogKind.Info);
        }
        catch (Exception ex)
        {
            AppendLog($"Error: {ex.Message}", LogKind.Error);
            await _Dialogs.ShowMessageAsync("Cleanup failed", ex.Message, isError: true);
        }
        finally
        {
            IsCleaning = false;
        }

        // Re-scan to show reclaimed space (FR-4.4).
        await RescanAsync();

        if (before is { } b && _LastScan is not null)
        {
            var reclaimed = b - _LastScan.TotalBytes;
            var summary = reclaimed > 0
                ? $"Reclaimed {ByteSize.Format(reclaimed)}."
                : "No measurable space was reclaimed.";
            await _Dialogs.ShowMessageAsync("Cleanup complete", summary);
        }
    }

    // ---------------------------------------------------------------------
    //  Log panel commands
    // ---------------------------------------------------------------------

    [RelayCommand]
    private void ToggleLog() => IsLogVisible = !IsLogVisible;

    [RelayCommand]
    private async Task CopyLogAsync()
    {
        var text = string.Join(Environment.NewLine, Log.Select(l => $"[{l.Timestamp}] {l.Text}"));
        await _Dialogs.CopyToClipboardAsync(text);
    }

    [RelayCommand]
    private void ClearLog()
    {
        Log.Clear();
        HasLog = false;
    }

    // ---------------------------------------------------------------------
    //  Logging helpers
    // ---------------------------------------------------------------------

    private void AppendLog(string text, LogKind kind)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Log.Add(new LogEntry(timestamp, text, kind));
        HasLog = true;
    }

    /// <summary>Append from a non-UI thread (CLI stream callbacks).</summary>
    private void PostLog(string text, LogKind kind)
    {
        if (Dispatcher.UIThread.CheckAccess())
            AppendLog(text, kind);
        else
            Dispatcher.UIThread.Post(() => AppendLog(text, kind));
    }

    private static string TrimPath(string path)
    {
        if (path.Length <= 48)
            return path;
        return "…" + path[^47..];
    }
}
