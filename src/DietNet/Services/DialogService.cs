using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using DietNet.Views;

namespace DietNet.Services;

/// <summary>
/// Presents dialogs modally over the main window. Kept out of the ViewModels so they
/// stay unit-testable and platform-agnostic (NFR-4).
/// </summary>
public sealed class DialogService(Window owner) : IDialogService
{
    public Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        var dialog = new ConfirmDialog(request);
        return dialog.ShowDialog<bool>(owner);
    }

    public Task ShowMessageAsync(string title, string message, bool isError = false)
    {
        var dialog = new ConfirmDialog(new ConfirmRequest
        {
            Title = title,
            Message = message,
            ConfirmLabel = "OK",
            CancelLabel = string.Empty, // hidden — informational only
            IsDestructive = isError,
        });
        return dialog.ShowDialog<bool>(owner);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });

        var folder = folders.FirstOrDefault();
        return folder?.TryGetLocalPath();
    }

    public async Task CopyToClipboardAsync(string text)
    {
        var clipboard = owner.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(text);
    }

    public Task OpenUrlAsync(string url)
    {
        if (!string.IsNullOrWhiteSpace(url))
            Launch(url);
        return Task.CompletedTask;
    }

    public Task RevealInFileManagerAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return Task.CompletedTask;

        if (OperatingSystem.IsWindows())
        {
            // /select highlights the file within its folder.
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo("open", $"-R \"{path}\""));
        }
        else
        {
            // No portable "select file" on Linux; open the containing directory.
            var dir = Path.GetDirectoryName(path) ?? path;
            Launch(dir);
        }
        return Task.CompletedTask;
    }

    /// <summary>Hand a URL or path to the OS default handler.</summary>
    private static void Launch(string target)
    {
        if (OperatingSystem.IsWindows())
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        else if (OperatingSystem.IsMacOS())
            Process.Start("open", target);
        else
            Process.Start("xdg-open", target);
    }
}
