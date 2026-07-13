using System;
using System.Threading;
using System.Threading.Tasks;
using DietNet.Models;

namespace DietNet.Services;

public interface IUpdateService
{
    /// <summary>
    /// Query GitHub for the latest published release and compare it to the running
    /// version. This is the only outbound network call DietNet makes, and it only
    /// happens when the user explicitly asks to check. Never throws — transport and
    /// parsing failures come back as <see cref="UpdateCheckStatus.Failed"/>.
    /// </summary>
    /// <param name="currentVersion">The running version (e.g. "1.0.0", with or without a leading 'v').</param>
    Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Download the update's platform asset to the user's Downloads folder (or temp
    /// as a fallback), reporting 0..1 progress. Returns the full path of the saved
    /// file. DietNet never overwrites the running executable itself — the user
    /// unzips and replaces it, matching the manual install flow in the README.
    /// </summary>
    Task<string> DownloadAsync(UpdateInfo update, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}
