using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Trailer2Strm.Services;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.Tasks;

/// <summary>
/// Runs after a full library scan/refresh to process any items that were missed
/// by the event-driven path (e.g. items whose metadata did not change during
/// the scan and therefore did not fire <see cref="ILibraryManager.ItemUpdated"/>).
/// </summary>
public class Trailer2StrmPostScanTask : ILibraryPostScanTask
{
    private readonly TrailerScanService _scanService;
    private readonly ILogger<Trailer2StrmPostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="Trailer2StrmPostScanTask"/> class.
    /// </summary>
    /// <param name="scanService">Instance of the <see cref="TrailerScanService"/>.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{Trailer2StrmPostScanTask}"/> interface.</param>
    public Trailer2StrmPostScanTask(TrailerScanService scanService, ILogger<Trailer2StrmPostScanTask> logger)
    {
        _scanService = scanService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the task name.
    /// </summary>
    public string Name => "Trailer2Strm Post-Scan";

    /// <summary>
    /// Gets the task category.
    /// </summary>
    public string Category => "Trailer2Strm";

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Trailer2Strm post-scan task started");
        await _scanService.RunAsync(progress, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Trailer2Strm post-scan task finished");
    }
}
