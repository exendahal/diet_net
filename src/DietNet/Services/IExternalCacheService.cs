using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IExternalCacheService
{
    /// <summary>
    /// Locate and size the developer caches relevant to this OS (FR-6.1, v2).
    /// Read-only; sizes are measured off-thread. Non-existent caches are omitted.
    /// </summary>
    Task<IReadOnlyList<ExternalCache>> ScanAsync(CancellationToken cancellationToken = default);
}
