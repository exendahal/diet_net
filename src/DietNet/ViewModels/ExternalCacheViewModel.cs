using System.Windows.Input;
using DietNet.Models;

namespace DietNet.ViewModels;

/// <summary>Display wrapper for a developer cache row (FR-6 / v2).</summary>
public sealed class ExternalCacheViewModel(
    ExternalCache cache,
    ICommand copyCommand,
    ICommand clearCommand) : ViewModelBase
{
    public ExternalCache Cache { get; } = cache;
    public string Name => Cache.Name;
    public string Description => Cache.Description;
    public string Path => Cache.Path;
    public string SizeDisplay => ByteSize.Format(Cache.SizeBytes);
    public ExternalCacheKind Kind => Cache.Kind;
    public bool SupportsInAppClear => Cache.SupportsInAppClear;
    public string CleanupCommand => Cache.CleanupCommand;

    public ICommand CopyCommand { get; } = copyCommand;
    public ICommand ClearCommand { get; } = clearCommand;
}
