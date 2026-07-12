using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using DietNet.Models;

namespace DietNet.ViewModels;

/// <summary>Display wrapper for an installed workload with its Uninstall command (UI 5.1).</summary>
public sealed partial class WorkloadItemViewModel(WorkloadInfo info, ICommand uninstallCommand) : ViewModelBase
{
    public WorkloadInfo Info { get; } = info;
    public string Id => Info.Id;
    public string ManifestVersion => Info.ManifestVersion;
    public string Source => Info.Source;

    public ICommand UninstallCommand { get; } = uninstallCommand;

    /// <summary>Best-effort disk estimate correlated from packs (FR-3.2); "—" when unknown.</summary>
    [ObservableProperty]
    private string _EstimatedSizeDisplay = "—";

    [ObservableProperty]
    private bool _HasEstimate;
}
