using System.Collections.Generic;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IDotnetLocatorService
{
    /// <summary>
    /// Resolve the dotnet root using the platform priority order (FR-1.1) and,
    /// if found, enumerate its SDKs and runtimes (FR-1.3). Returns null when no
    /// installation can be located (FR-1.4).
    /// </summary>
    Task<DotnetInstallation?> LocateAsync();

    /// <summary>Validate and load an installation from a user-chosen path (FR-1.2).</summary>
    Task<DotnetInstallation?> LoadFromPathAsync(string rootPath);

    /// <summary>Candidate well-known roots for the current OS, for the "browse" hint.</summary>
    IReadOnlyList<string> WellKnownRoots { get; }
}
