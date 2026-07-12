using System.Threading.Tasks;

namespace DietNet.Services;

public interface IDialogService
{
    /// <summary>
    /// Show a confirmation dialog for a destructive action. The dialog defaults to
    /// Cancel (NFR-2) and shows the exact command that will run (UI 5.2).
    /// Returns true only if the user explicitly confirms.
    /// </summary>
    Task<bool> ConfirmAsync(ConfirmRequest request);

    /// <summary>Show an informational message (e.g. an error report).</summary>
    Task ShowMessageAsync(string title, string message, bool isError = false);

    /// <summary>Let the user browse to a dotnet root (FR-1.2). Null if cancelled.</summary>
    Task<string?> PickFolderAsync(string title);

    /// <summary>Copy text to the system clipboard (log / CLI command copy).</summary>
    Task CopyToClipboardAsync(string text);

    /// <summary>Open a URL in the user's default browser (e.g. the GitHub release page).</summary>
    Task OpenUrlAsync(string url);

    /// <summary>Reveal a downloaded file in the OS file manager (Explorer/Finder/xdg).</summary>
    Task RevealInFileManagerAsync(string path);
}

/// <summary>Parameters for a confirmation dialog.</summary>
public sealed class ConfirmRequest
{
    public required string Title { get; init; }
    public required string Message { get; init; }

    /// <summary>The verbatim command that will execute, shown mono-spaced.</summary>
    public string? CommandText { get; init; }

    /// <summary>Extra consequence text shown beneath the message.</summary>
    public string? Consequence { get; init; }

    public string ConfirmLabel { get; init; } = "Confirm";
    public string CancelLabel { get; init; } = "Cancel";

    /// <summary>Styles the confirm button as destructive (red) when true.</summary>
    public bool IsDestructive { get; init; } = true;

    // --- Binding helpers for the dialog view ---
    public bool HasCommand => !string.IsNullOrWhiteSpace(CommandText);
    public bool HasConsequence => !string.IsNullOrWhiteSpace(Consequence);
    public bool HasCancel => !string.IsNullOrWhiteSpace(CancelLabel);
    public bool ConfirmIsDanger => IsDestructive;
    public bool ConfirmIsAccent => !IsDestructive;
}
