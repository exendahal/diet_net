using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using DietNet.Models;

namespace DietNet.ViewModels;

/// <summary>Display wrapper for an installed SDK with its Uninstall command.</summary>
public sealed partial class SdkItemViewModel(SdkInfo info, ICommand uninstallCommand) : ViewModelBase
{
    public SdkInfo Info { get; } = info;
    public string Version => Info.Version;
    public string Path => Info.Path;

    public ICommand UninstallCommand { get; } = uninstallCommand;

    /// <summary>Disk size taken from the storage scan; "—" until the scan correlates it.</summary>
    [ObservableProperty]
    private string _SizeDisplay = "—";

    [ObservableProperty]
    private bool _HasSize;
}
