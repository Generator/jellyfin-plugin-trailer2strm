using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Events;
using Jellyfin.Plugin.Trailer2Strm.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.HostedServices;

/// <summary>
/// Listens for library item add/update events and generates trailer .strm files.
/// </summary>
/// <remarks>
/// <see cref="ILibraryManager.ItemAdded"/> fires before remote metadata providers
/// run, so <c>ProviderIds</c> are usually empty at that point. Items that already
/// carry an IMDb id (e.g. from local NFO files) are processed immediately;
/// everything else waits for either <see cref="IProviderManager.RefreshCompleted"/>
/// (precise, per-item) or a short timeout fallback. See templates/REPORT.md.
/// </remarks>
public class LibraryChangeHandler : IHostedService, IDisposable
{
    /// <summary>
    /// Maximum time to wait for metadata refresh before re-checking anyway.
    /// </summary>
    private static readonly TimeSpan MetadataTimeout = TimeSpan.FromMinutes(5);

    private readonly ILibraryManager _libraryManager;
    private readonly IProviderManager _providerManager;
    private readonly TrailerScanService _scanService;
    private readonly ILogger<LibraryChangeHandler> _logger;
    private readonly SemaphoreSlim _concurrency = new(2, 2);
    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryChangeHandler"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="providerManager">Instance of the <see cref="IProviderManager"/> interface.</param>
    /// <param name="scanService">Instance of the <see cref="TrailerScanService"/>.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{LibraryChangeHandler}"/> interface.</param>
    public LibraryChangeHandler(
        ILibraryManager libraryManager,
        IProviderManager providerManager,
        TrailerScanService scanService,
        ILogger<LibraryChangeHandler> logger)
    {
        _libraryManager = libraryManager;
        _providerManager = providerManager;
        _scanService = scanService;
        _logger = logger;
    }

    /// <summary>
    /// Starts the hosted service and subscribes to library item add/update events.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _libraryManager.ItemAdded += OnItemAdded;
        _libraryManager.ItemUpdated += OnItemUpdated;
        _logger.LogInformation("Trailer2Strm: Subscribing to library item add/update events");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops the hosted service and unsubscribes from library events.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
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

    /// <summary>
    /// Releases the hosted service's disposable resources.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the hosted service's disposable resources.
    /// </summary>
    /// <param name="disposing">Whether managed resources should be disposed.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _concurrency.Dispose();
            _cancellationTokenSource?.Dispose();
        }
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is not (Movie or Series))
        {
            return;
        }

        var token = _cancellationTokenSource?.Token ?? CancellationToken.None;

        if (HasImdbId(e.Item))
        {
            _ = ProcessItemSafeAsync(e.Item, token);
            return;
        }

        _logger.LogDebug(
            "Deferring \"{Name}\" ({Type}) — no IMDb id yet, waiting for metadata refresh",
            e.Item.Name,
            e.Item.GetType().Name);
        _ = WaitForMetadataAsync(e.Item.Id, token);
    }

    private void OnItemUpdated(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is not (Movie or Series))
        {
            return;
        }

        _ = ProcessItemSafeAsync(e.Item, _cancellationTokenSource?.Token ?? CancellationToken.None);
    }

    private async Task ProcessItemSafeAsync(BaseItem item, CancellationToken cancellationToken)
    {
        await _concurrency.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _scanService.ProcessItemAsync(item, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing item {Name}", item.Name);
        }
        finally
        {
            _concurrency.Release();
        }
    }

    private async Task WaitForMetadataAsync(Guid itemId, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(MetadataTimeout);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<GenericEventArgs<BaseItem>>? handler = null;
        handler = (s, e) =>
        {
            if (e.Argument.Id == itemId && HasImdbId(e.Argument))
            {
                timeoutCts.Cancel(); // cancel the timeout timer
                _providerManager.RefreshCompleted -= handler;
                tcs.TrySetResult(true);
            }
        };

        _providerManager.RefreshCompleted += handler;

        try
        {
            await tcs.Task.ConfigureAwait(false);
            var item = _libraryManager.GetItemById(itemId);
            if (item is not null)
            {
                await ProcessItemSafeAsync(item, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host shutdown — pending work is covered by the next scan.
        }
        catch (OperationCanceledException)
        {
            // Timeout: re-check once more; if still no IMDb id, ProcessItemAsync logs the warning.
            var item = _libraryManager.GetItemById(itemId);
            if (item is not null)
            {
                await ProcessItemSafeAsync(item, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _providerManager.RefreshCompleted -= handler;
            timeoutCts.Dispose();
        }
    }

    private static bool HasImdbId(BaseItem item)
    {
        return item.ProviderIds.TryGetValue("Imdb", out var imdbId) && !string.IsNullOrEmpty(imdbId);
    }
}
