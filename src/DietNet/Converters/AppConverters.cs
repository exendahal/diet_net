using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DietNet.Models;
using DietNet.ViewModels;

namespace DietNet.Converters;

/// <summary>Central place for the app's value converters, exposed as static singletons.</summary>
public static class AppConverters
{
    /// <summary>0..1 fraction → a proportional <see cref="GridLength"/> star weight.</summary>
    public static readonly IValueConverter FractionToFillStar =
        new FuncValueConverter<double, GridLength>(f =>
            new GridLength(Math.Clamp(f, 0.001, 1d), GridUnitType.Star));

    public static readonly IValueConverter FractionToRestStar =
        new FuncValueConverter<double, GridLength>(f =>
            new GridLength(Math.Clamp(1d - f, 0.001, 1d), GridUnitType.Star));

    /// <summary>Storage category → its accent brush (for bar fills / dots).</summary>
    public static readonly IValueConverter CategoryToBrush =
        new FuncValueConverter<StorageCategory, IBrush>(category => category switch
        {
            StorageCategory.Packs => Brush("#10B981"),
            StorageCategory.Sdk => Brush("#3B82F6"),
            StorageCategory.Shared => Brush("#8B5CF6"),
            StorageCategory.Manifests => Brush("#F59E0B"),
            StorageCategory.Templates => Brush("#EC4899"),
            StorageCategory.Metadata => Brush("#64748B"),
            StorageCategory.LibraryPacks => Brush("#06B6D4"),
            _ => Brush("#94A3B8"),
        });

    /// <summary>External cache kind → accent brush.</summary>
    public static readonly IValueConverter CacheKindToBrush =
        new FuncValueConverter<ExternalCacheKind, IBrush>(kind => kind switch
        {
            ExternalCacheKind.NuGet => Brush("#3B82F6"),
            ExternalCacheKind.Android => Brush("#10B981"),
            ExternalCacheKind.Xcode => Brush("#8B5CF6"),
            _ => Brush("#94A3B8"),
        });

    /// <summary>Log line kind → text colour.</summary>
    public static readonly IValueConverter LogKindToBrush =
        new FuncValueConverter<LogKind, IBrush>(kind => kind switch
        {
            LogKind.Error => Brush("#F0566B"),
            LogKind.Success => Brush("#23C58D"),
            LogKind.Info => Brush("#8B94A2"),
            _ => Brush("#C6CDD8"),
        });

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));
}

/// <summary>
/// Converts <see cref="ThemeVariant"/> selection helpers. Kept as a class converter
/// because it needs the target type at runtime.
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString() == parameter?.ToString();

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
