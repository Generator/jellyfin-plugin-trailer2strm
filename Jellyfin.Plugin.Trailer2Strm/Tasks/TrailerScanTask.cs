using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Trailer2Strm.Services;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.Tasks;

/// <summary>
/// Scheduled task that scans libraries and generates .strm files with IMDb trailer URLs.
/// </summary>
public class TrailerScanTask : IScheduledTask
{
    private readonly TrailerScanService _scanService;
    private readonly ILogger<TrailerScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrailerScanTask"/> class.
    /// </summary>
    /// <param name="scanService">Instance of the <see cref="TrailerScanService"/>.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{TrailerScanTask}"/> interface.</param>
    public TrailerScanTask(TrailerScanService scanService, ILogger<TrailerScanTask> logger)
    {
        _scanService = scanService;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Generate Trailer .strm Files";

    /// <inheritdoc />
    public string Key => "Trailer2StrmScan";

    /// <inheritdoc />
    public string Description => "Scans libraries and generates .strm files with IMDb trailer URLs for movies and TV shows.";

    /// <inheritdoc />
    public string Category => "Trailer2Strm";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Default schedule: daily at 3 AM. The schedule can be changed or the
        // task disabled from Dashboard → Scheduled Tasks.
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3).Ticks
        };
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Trailer2Strm scan task started");
        await _scanService.RunAsync(progress, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Trailer2Strm scan task finished");
    }
}