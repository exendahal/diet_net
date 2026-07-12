namespace DietNet.ViewModels;

/// <summary>One timestamped line in the live CLI log panel (UI 5.1).</summary>
public sealed record LogEntry(string Timestamp, string Text, LogKind Kind);

public enum LogKind
{
    Info,
    Output,
    Error,
    Success,
}
