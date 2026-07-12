using System.Collections.Generic;
using System.Collections.ObjectModel;
using DietNet.Models;

namespace DietNet.ViewModels;

/// <summary>
/// Display wrapper for a <see cref="StorageNode"/> row in the breakdown tree.
/// Carries a pre-computed proportional bar fraction (FR-2.5) and category metadata
/// used for the icon/accent colour.
/// </summary>
public sealed class StorageItemViewModel : ViewModelBase
{
    public StorageItemViewModel(StorageNode node, long relativeTo)
    {
        Node = node;
        Name = node.Name;
        SizeBytes = node.SizeBytes;
        SizeDisplay = ByteSize.Format(node.SizeBytes);
        FileCountDisplay = node.FileCount > 0 ? $"{node.FileCount:N0} files" : string.Empty;
        Category = node.Category;
        Path = node.Path;
        BarFraction = relativeTo > 0 ? (double)node.SizeBytes / relativeTo : 0d;
        HasUnmeasured = node.UnmeasuredBytes > 0;

        Children = new ObservableCollection<StorageItemViewModel>();
    }

    public StorageNode Node { get; }
    public string Name { get; }
    public long SizeBytes { get; }
    public string SizeDisplay { get; }
    public string FileCountDisplay { get; }
    public StorageCategory Category { get; }
    public string Path { get; }

    /// <summary>0..1 width of the proportional bar relative to the largest sibling.</summary>
    public double BarFraction { get; }

    public bool HasUnmeasured { get; }

    public ObservableCollection<StorageItemViewModel> Children { get; }

    public bool HasChildren => Children.Count > 0;

    /// <summary>Short category label shown as a subtle tag on top-level rows.</summary>
    public string CategoryTag => Category switch
    {
        StorageCategory.Packs => "PACKS",
        StorageCategory.Sdk => "SDK",
        StorageCategory.Shared => "RUNTIME",
        StorageCategory.Manifests => "MANIFESTS",
        StorageCategory.Templates => "TEMPLATES",
        StorageCategory.Metadata => "METADATA",
        StorageCategory.LibraryPacks => "LIBRARY",
        _ => "OTHER",
    };

    public void AddChildren(IEnumerable<StorageItemViewModel> children)
    {
        foreach (var child in children)
            Children.Add(child);
        OnPropertyChanged(nameof(HasChildren));
    }
}
