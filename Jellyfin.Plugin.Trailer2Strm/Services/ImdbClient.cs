using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// Client for the IMDb GraphQL API video gallery.
/// </summary>
public sealed class ImdbClient : IDisposable
{
    private const string GraphQlUrl = "https://caching.graphql.imdb.com/";

    /// <summary>Page size for video gallery pagination.</summary>
    private const int PageSize = 100;

    /// <summary>Maximum number of retries when IMDb returns HTTP 429 (rate limit).</summary>
    private const int MaxRetries = 3;

    private const string VideoStripQuery = """
        query TitleVideos($const: ID!, $first: Int!, $after: ID) {
          title(id: $const) {
            id
            titleText {
              text
            }
            videoStrip(first: $first, after: $after) {
              edges {
                node {
                  id
                  name {
                    value
                  }
                  contentType {
                    displayName {
                      value
                    }
                  }
                  createdDate
                  playbackURLs {
                    url
                    videoDefinition
                  }
                }
              }
              pageInfo {
                hasNextPage
                endCursor
              }
            }
          }
        }
        """;

    /// <summary>Base backoff delay for rate-limit retries; grows with each attempt.</summary>
    private static readonly TimeSpan BaseBackoff = TimeSpan.FromSeconds(5);

    private static readonly Dictionary<string, string> DefinitionQuality = new(StringComparer.Ordinal)
    {
        ["DEF_1080p"] = "1080p",
        ["DEF_720p"] = "720p",
        ["DEF_480p"] = "480p",
        ["DEF_360p"] = "360p",
        ["DEF_240p"] = "240p",
        ["DEF_AUTO"] = "AUTO",
        ["DEF_SD"] = "SD"
    };

    private readonly ILogger<ImdbClient> _logger;
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImdbClient"/> class.
    /// </summary>
    /// <param name="logger">Instance of the <see cref="ILogger{ImdbClient}"/> interface.</param>
    public ImdbClient(ILogger<ImdbClient> logger)
    {
        _logger = logger;
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "https://www.imdb.com");
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.imdb.com/");

        // IMDb's CloudFront WAF rejects requests without the web client identifier (HTTP 403).
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("x-imdb-client-name", "imdb-web-next");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Fetches the video gallery for an IMDb title, following pagination until exhausted.
    /// </summary>
    /// <param name="imdbId">The IMDb id (e.g. "tt1375666").</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of videos in the gallery.</returns>
    public async Task<List<Trailer>> FetchVideoGalleryAsync(string imdbId, CancellationToken cancellationToken)
    {
        var trailers = new List<Trailer>();
        string? after = null;

        do
        {
            using var document = await FetchVideoPageAsync(imdbId, after, cancellationToken).ConfigureAwait(false);

            if (document.RootElement.TryGetProperty("errors", out var errors) &&
                errors.ValueKind == JsonValueKind.Array &&
                errors.GetArrayLength() > 0)
            {
                _logger.LogWarning("IMDb GraphQL errors for {ImdbId}: {Error}", imdbId, errors[0].GetProperty("message").GetString());
                throw new InvalidOperationException($"IMDb GraphQL errors for {imdbId}: {errors[0].GetProperty("message").GetString()}");
            }

            var (pageTrailers, hasNextPage, endCursor) = ParseVideoStrip(document.RootElement);
            trailers.AddRange(pageTrailers);
            after = hasNextPage ? endCursor : null;
        }
        while (after is not null);

        return trailers;
    }

    /// <summary>
    /// Sends a single video-gallery page request, retrying with exponential backoff
    /// when IMDb returns HTTP 429 (Too Many Requests).
    /// </summary>
    /// <param name="imdbId">The IMDb id.</param>
    /// <param name="after">The pagination cursor, or null for the first page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The parsed JSON document for the page.</returns>
    private async Task<JsonDocument> FetchVideoPageAsync(string imdbId, string? after, CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt <= MaxRetries; attempt++)
        {
            var payload = new
            {
                operationName = "TitleVideos",
                variables = new { @const = imdbId, first = PageSize, after },
                query = VideoStripQuery
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, GraphQlUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? TimeSpan.FromSeconds(BaseBackoff.TotalSeconds * (attempt + 1));
                _logger.LogWarning(
                    "IMDb rate-limited (429) for {ImdbId}, retry {Attempt}/{MaxRetries} after {Delay}s",
                    imdbId,
                    attempt + 1,
                    MaxRetries,
                    retryAfter.TotalSeconds);
                await Task.Delay(retryAfter, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("IMDb returned HTTP {StatusCode} for {ImdbId}", (int)response.StatusCode, imdbId);
                throw new InvalidOperationException($"IMDb returned HTTP {(int)response.StatusCode} for {imdbId}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return JsonDocument.Parse(json);
        }

        throw new InvalidOperationException($"IMDb rate-limited after {MaxRetries} retries for {imdbId}");
    }

    private static (List<Trailer> Trailers, bool HasNextPage, string? EndCursor) ParseVideoStrip(JsonElement root)
    {
        var trailers = new List<Trailer>();

        if (!root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("title", out var title) ||
            !title.TryGetProperty("videoStrip", out var videoStrip) ||
            videoStrip.ValueKind != JsonValueKind.Object ||
            !videoStrip.TryGetProperty("edges", out var edges) ||
            edges.ValueKind != JsonValueKind.Array)
        {
            return (trailers, false, null);
        }

        foreach (var edge in edges.EnumerateArray())
        {
            if (!edge.TryGetProperty("node", out var node))
            {
                continue;
            }

            var id = GetString(node, "id");
            var name = GetString(node, "name", "value");
            var type = GetString(node, "contentType", "displayName", "value");
            var createdDate = GetString(node, "createdDate");

            var playback = new Dictionary<string, string>(StringComparer.Ordinal);
            if (node.TryGetProperty("playbackURLs", out var playbackUrls) &&
                playbackUrls.ValueKind == JsonValueKind.Array)
            {
                foreach (var playbackUrl in playbackUrls.EnumerateArray())
                {
                    var url = GetString(playbackUrl, "url");
                    var definition = GetString(playbackUrl, "videoDefinition");
                    var quality = MapVideoDefinition(definition);
                    if (quality is not null && !string.IsNullOrEmpty(url))
                    {
                        playback[quality] = url;
                    }
                }
            }

            var trailer = new Trailer
            {
                Id = id,
                Name = name,
                Site = "IMDb",
                Type = type,
                Official = false,
                PublishedAt = ParseDate(createdDate)
            };

            foreach (var kvp in playback)
            {
                trailer.Playback[kvp.Key] = kvp.Value;
            }

            trailers.Add(trailer);
        }

        var hasNextPage = false;
        string? endCursor = null;
        if (videoStrip.TryGetProperty("pageInfo", out var pageInfo) &&
            pageInfo.ValueKind == JsonValueKind.Object)
        {
            if (pageInfo.TryGetProperty("hasNextPage", out var hasNextPageEl) &&
                hasNextPageEl.ValueKind == JsonValueKind.True)
            {
                hasNextPage = true;
            }

            endCursor = GetString(pageInfo, "endCursor");
            if (string.IsNullOrEmpty(endCursor))
            {
                endCursor = null;
            }
        }

        return (trailers, hasNextPage, endCursor);
    }

    private static string GetString(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var key in path)
        {
            if (!current.TryGetProperty(key, out current))
            {
                return string.Empty;
            }
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() ?? string.Empty : string.Empty;
    }

    private static string? MapVideoDefinition(string? videoDefinition)
    {
        if (string.IsNullOrEmpty(videoDefinition))
        {
            return null;
        }

        return DefinitionQuality.TryGetValue(videoDefinition, out var quality) ? quality : null;
    }

    private static DateTime ParseDate(string value)
    {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : DateTime.MinValue;
    }
}