namespace DietNet.Models;

/// <summary>Result of running an external process (dotnet CLI or elevated command).</summary>
public sealed record CliResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Success => ExitCode == 0;
}
