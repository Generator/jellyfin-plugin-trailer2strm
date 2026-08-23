using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Trailer2Strm.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// Scans libraries and generates .strm files with IMDb trailer URLs.
/// </summary>
public class TrailerScanService
{
    private readonly ILibraryManager _libraryManager;
    private readonly ImdbClient _imdbClient;
    private readonly TrailerFilter _trailerFilter;
    private readonly StrmWriter _strmWriter;
    private readonly ILogger<TrailerScanService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrailerScanService"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="imdbClient">Instance of the <see cref="ImdbClient"/>.</param>
    /// <param name="trailerFilter">Instance of the <see cref="TrailerFilter"/>.</param>
    /// <param name="strmWriter">Instance of the <see cref="StrmWriter"/>.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{TrailerScanService}"/> interface.</param>
    public TrailerScanService(
        ILibraryManager libraryManager,
        ImdbClient imdbClient,
        TrailerFilter trailerFilter,
        StrmWriter strmWriter,
        ILogger<TrailerScanService> logger)
    {
        _libraryManager = libraryManager;
        _imdbClient = imdbClient;
        _trailerFilter = trailerFilter;
        _strmWriter = strmWriter;
        _logger = logger;
    }

    /// <summary>
    /// Runs the trailer scan across all configured libraries and item types.
    /// </summary>
    /// <param name="progress">The progress reporter.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public async Task RunAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Trailer2StrmPlugin.Instance?.Configuration ?? new PluginConfiguration();
        var folderIds = ResolveLibraryFolderIds(config);

        _logger.LogInformation(
            "Starting Trailer2Strm scan (movies={EnableMovies}, series={EnableSeries}, libraries={LibraryCount})",
            config.EnableMovies,
            config.EnableSeries,
            folderIds.Count);

        var totalSteps = (config.EnableMovies ? 1 : 0) + (config.EnableSeries ? 1 : 0);
        var completedSteps = 0;

        if (config.EnableMovies)
        {
            await ProcessItemsAsync<Movie>(folderIds, config, "movie", TrailerKind.Movie, cancellationToken).ConfigureAwait(false);
            completedSteps++;
            progress?.Report((double)completedSteps / totalSteps);
        }

        if (config.EnableSeries)
        {
            await ProcessItemsAsync<Series>(folderIds, config, "tvshow", TrailerKind.Show, cancellationToken).ConfigureAwait(false);
            completedSteps++;
            progress?.Report((double)completedSteps / totalSteps);
        }

        _logger.LogInformation("Trailer2Strm scan complete");
    }

    private async Task ProcessItemsAsync<T>(List<Guid> folderIds, PluginConfiguration config, string prefix, TrailerKind kind, CancellationToken cancellationToken)
        where T : BaseItem
    {
        var query = new InternalItemsQuery
        {
            Recursive = true,
            IncludeItemTypes = [typeof(T) == typeof(Movie) ? BaseItemKind.Movie : BaseItemKind.Series]
        };

        if (config.LibraryFilterMode == FilterMode.OnlySelected)
        {
            query.AncestorIds = [.. folderIds];
        }

        var items = _libraryManager.GetItemList(query);
        _logger.LogInformation("Processing {Count} {Type} items", items.Count, kind);

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (config.LibraryFilterMode == FilterMode.AllExcept && !IsInSelectedLibrary(item, config))
            {
                continue;
            }

            if (!item.ProviderIds.TryGetValue("Imdb", out var imdbId) || string.IsNullOrEmpty(imdbId))
            {
                _logger.LogWarning("No IMDb ID for {Name} ({Type})", item.Name, item.GetType().Name);
                continue;
            }

            var strmPath = BuildStrmPath(item, prefix, config.Output);
            if (_strmWriter.ShouldSkip(strmPath, config.CreateNoTrailerMarker, config.RefreshTrailerBeforeExpiryHours))
            {
                _logger.LogDebug("Skipping {Path} (already processed)", strmPath);
                continue;
            }

            await ProcessItemCoreAsync(item, imdbId, strmPath, kind, config, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Processes a single item (used by the library change handler).
    /// </summary>
    /// <param name="item">The item to process.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public async Task ProcessItemAsync(BaseItem item, CancellationToken cancellationToken)
    {
        var config = Trailer2StrmPlugin.Instance?.Configuration ?? new PluginConfiguration();

        TrailerKind kind;
        string prefix;

        switch (item)
        {
            case Movie:
                if (!config.EnableMovies)
                {
                    _logger.LogDebug("Movies disabled — skipping \"{Name}\"", item.Name);
                    return;
                }

                kind = TrailerKind.Movie;
                prefix = "movie";
                break;
            case Series:
                if (!config.EnableSeries)
                {
                    _logger.LogDebug("Series disabled — skipping \"{Name}\"", item.Name);
                    return;
                }

                kind = TrailerKind.Show;
                prefix = "tvshow";
                break;
            default:
                _logger.LogDebug("Ignoring unsupported item type {Type} \"{Name}\"", item.GetType().Name, item.Name);
                return;
        }

        if (!IsInSelectedLibrary(item, config))
        {
            return; // reason logged by IsInSelectedLibrary
        }

        var imdbId = GetImdbId(item);
        if (string.IsNullOrEmpty(imdbId))
        {
            _logger.LogWarning("No IMDb ID for {Name} ({Type})", item.Name, item.GetType().Name);
            return;
        }

        var strmPath = BuildStrmPath(item, prefix, config.Output);
        if (_strmWriter.ShouldSkip(strmPath, config.CreateNoTrailerMarker, config.RefreshTrailerBeforeExpiryHours))
        {
            _logger.LogDebug("Skipping {Path} (already processed)", strmPath);
            return;
        }

        await ProcessItemCoreAsync(item, imdbId, strmPath, kind, config, cancellationToken).ConfigureAwait(false);
    }

    private async Task ProcessItemCoreAsync(
        BaseItem item,
        string imdbId,
        string strmPath,
        TrailerKind kind,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Processing {Name} ({ImdbId})", item.Name, imdbId);

        List<Trailer> trailers;
        try
        {
            trailers = await _imdbClient.FetchVideoGalleryAsync(imdbId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching trailers for {Name} ({ImdbId})", item.Name, imdbId);
            await Task.Delay(
                TimeSpan.FromSeconds(Math.Max(0, config.ApiDelaySeconds)),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        var filtered = _trailerFilter.FilterForType(trailers, kind);

        var best = _trailerFilter.SelectBest(filtered);
        if (best is not null)
        {
            var url = _trailerFilter.SelectBestQuality(best, config.Quality);
            if (!string.IsNullOrEmpty(url))
            {
                _strmWriter.WriteStrm(strmPath, url);
                _logger.LogInformation("Created {Path} for {Name}", strmPath, item.Name);
            }
            else
            {
                _logger.LogInformation("No playable trailer found for {Name}", item.Name);
                _strmWriter.WriteNoTrailer(strmPath, config.CreateNoTrailerMarker);
            }
        }
        else
        {
            _logger.LogInformation("No trailer found for {Name}", item.Name);
            _strmWriter.WriteNoTrailer(strmPath, config.CreateNoTrailerMarker);
        }

        await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, config.ApiDelaySeconds)), cancellationToken).ConfigureAwait(false);
    }

    private List<Guid> ResolveLibraryFolderIds(PluginConfiguration config)
    {
        if (config.LibraryFilter is null || config.LibraryFilter.Length == 0)
        {
            return [];
        }

        var rootFolder = _libraryManager.RootFolder;
        if (rootFolder is null)
        {
            return [];
        }

        var folderIds = new List<Guid>();
        var virtualChildren = rootFolder.VirtualChildren;
        if (virtualChildren is null)
        {
            return [];
        }

        foreach (var filterValue in config.LibraryFilter)
        {
            var matchedFolder = virtualChildren
                .OfType<Folder>()
                .FirstOrDefault(child =>
                    string.Equals(child.Id.ToString("N", CultureInfo.InvariantCulture), filterValue, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(child.Id.ToString(), filterValue, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(child.Name, filterValue, StringComparison.OrdinalIgnoreCase));

            if (matchedFolder is not null)
            {
                folderIds.Add(matchedFolder.Id);
            }
        }

        return folderIds;
    }

    private bool IsInSelectedLibrary(BaseItem item, PluginConfiguration config)
    {
        if (config.LibraryFilter is null || config.LibraryFilter.Length == 0)
        {
            return true;
        }

        // Use the library manager's canonical collection-folder resolution rather
        // than GetTopParent(), which can return an intermediate physical folder
        // during scan-time events and mismatch the IDs stored in settings.
        var collectionFolders = _libraryManager.GetCollectionFolders(item).ToList();
        if (collectionFolders.Count == 0)
        {
            _logger.LogWarning(
                "Could not resolve the library of \"{Name}\" ({ItemId}) — treating as unfiltered",
                item.Name,
                item.Id);
            return true;
        }

        var isSelected = config.LibraryFilter.Any(filterValue =>
            collectionFolders.Any(folder =>
                string.Equals(folder.Id.ToString("N", CultureInfo.InvariantCulture), filterValue, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(folder.Id.ToString(), filterValue, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(folder.Name, filterValue, StringComparison.OrdinalIgnoreCase)));

        _logger.LogDebug(
            "Library filter: \"{Name}\" belongs to {LibraryCount} collection folder(s) [{Names}] — selected={IsSelected} (mode={Mode})",
            item.Name,
            collectionFolders.Count,
            string.Join(", ", collectionFolders.Select(f => $"\"{f.Name}\"")),
            isSelected,
            config.LibraryFilterMode);

        return config.LibraryFilterMode == FilterMode.OnlySelected ? isSelected : !isSelected;
    }

    private static string? GetImdbId(BaseItem item)
    {
        return item.ProviderIds.TryGetValue("Imdb", out var imdbId) && !string.IsNullOrEmpty(imdbId)
            ? imdbId
            : null;
    }

    private static string BuildStrmPath(BaseItem item, string prefix, string output)
    {
        var dir = item.IsFolder ? item.Path : (Path.GetDirectoryName(item.Path) ?? item.Path);
        return Path.Combine(dir, $"{prefix}.{output}.strm");
    }
}