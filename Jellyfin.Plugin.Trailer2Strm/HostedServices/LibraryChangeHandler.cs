using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Trailer2Strm.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.HostedServices;

/// <summary>
/// Listens for library item add/update events and generates trailer .strm files.
/// </summary>
public class LibraryChangeHandler : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly TrailerScanService _scanService;
    private readonly ILogger<LibraryChangeHandler> _logger;
    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryChangeHandler"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="scanService">Instance of the <see cref="TrailerScanService"/>.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{LibraryChangeHandler}"/> interface.</param>
    public LibraryChangeHandler(
        ILibraryManager libraryManager,
        TrailerScanService scanService,
        ILogger<LibraryChangeHandler> logger)
    {
        _libraryManager = libraryManager;
        _scanService = scanService;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _libraryManager.ItemAdded += OnItemAdded;
        _libraryManager.ItemUpdated += OnItemUpdated;
        _logger.LogInformation("Trailer2Strm: Subscribing to library item add/update events");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_cancellationTokenSource is not null)
        {
            await _cancellationTokenSource.CancelAsync().ConfigureAwait(false);
        }

        _libraryManager.ItemAdded -= OnItemAdded;
        _libraryManager.ItemUpdated -= OnItemUpdated;
        return;
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs e)
    {
        _ = ProcessItemAsync(e.Item, _cancellationTokenSource?.Token ?? CancellationToken.None);
    }

    private void OnItemUpdated(object? sender, ItemChangeEventArgs e)
    {
        _ = ProcessItemAsync(e.Item, _cancellationTokenSource?.Token ?? CancellationToken.None);
    }

    private async Task ProcessItemAsync(BaseItem item, CancellationToken cancellationToken)
    {
        try
        {
            await _scanService.ProcessItemAsync(item, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing item {Name}", item.Name);
        }
    }
}