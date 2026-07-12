using System;
using System.Globalization;

namespace DietNet.Models;

/// <summary>
/// Human-readable formatting of byte counts (FR/NFR-3: "KB/MB/GB, 1 decimal").
/// Uses binary units (1 KB = 1024 B) which matches how disk tooling reports sizes.
/// </summary>
public static class ByteSize
{
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

    public static string Format(long bytes)
    {
        if (bytes < 0) return "—";
        if (bytes == 0) return "0 B";

        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // Whole bytes read cleaner without a decimal.
        var format = unit == 0 ? "0" : "0.0";
        return string.Create(CultureInfo.InvariantCulture, $"{value.ToString(format, CultureInfo.InvariantCulture)} {Units[unit]}");
    }

    /// <summary>Compact form for tight spaces, e.g. "12.4G".</summary>
    public static string FormatCompact(long bytes)
    {
        var formatted = Format(bytes);
        return formatted.Replace(" B", "B").Replace(" KB", "K")
            .Replace(" MB", "M").Replace(" GB", "G").Replace(" TB", "T");
    }
}
