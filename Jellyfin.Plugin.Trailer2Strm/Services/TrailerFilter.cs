using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// The kind of item a trailer is being selected for.
/// </summary>
public enum TrailerKind
{
    /// <summary>
    /// A movie.
    /// </summary>
    Movie,

    /// <summary>
    /// A TV show (series).
    /// </summary>
    Show
}

/// <summary>
/// Filtering and selection logic for IMDb trailers.
/// </summary>
public partial class TrailerFilter
{
    private static readonly string[] QualityLadder = ["1080p", "720p", "480p", "360p", "240p", "AUTO", "SD"];

    /// <summary>
    /// Filters trailers for a movie or TV show.
    /// </summary>
    /// <param name="trailers">The trailers from the IMDb video gallery.</param>
    /// <param name="kind">The item kind (Movie or Show).</param>
    /// <returns>The filtered trailers.</returns>
    public IReadOnlyList<Trailer> FilterForType(IReadOnlyList<Trailer> trailers, TrailerKind kind)
    {
        return trailers.Where(t =>
            string.Equals(t.Type, "Trailer", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Site, "IMDb", StringComparison.OrdinalIgnoreCase) &&
            !IsTeaser(t.Name) &&
            (kind == TrailerKind.Movie || IsOfficialTrailer(t.Name) || IsSeasonOne(t.Name))).ToList();
    }

    /// <summary>
    /// Selects the best trailer (newest first).
    /// </summary>
    /// <param name="trailers">The filtered trailers.</param>
    /// <returns>The best trailer, or null if none.</returns>
    public Trailer? SelectBest(IReadOnlyList<Trailer> trailers)
    {
        return trailers.OrderByDescending(t => t.PublishedAt).FirstOrDefault();
    }

    /// <summary>
    /// Selects the best quality playback URL for a trailer.
    /// </summary>
    /// <param name="trailer">The trailer.</param>
    /// <param name="preferredQuality">The preferred quality (e.g. "1080p").</param>
    /// <returns>The playback URL, or null if none available.</returns>
    public string? SelectBestQuality(Trailer trailer, string preferredQuality)
    {
        var preferredIndex = Array.FindIndex(
            QualityLadder,
            quality => string.Equals(quality, preferredQuality, StringComparison.Ordinal));
        var ordered = preferredIndex >= 0
            ? QualityLadder.Skip(preferredIndex)
            : new[] { preferredQuality }.Concat(QualityLadder);
        foreach (var quality in ordered)
        {
            if (trailer.Playback.TryGetValue(quality, out var url) && !string.IsNullOrEmpty(url))
            {
                return url;
            }
        }

        return null;
    }

    private static bool IsTeaser(string name)
    {
        return TeaserRegex().IsMatch(name);
    }

    private static bool IsOfficialTrailer(string name)
    {
        return OfficialTrailerRegex().IsMatch(name);
    }

    private static bool IsSeasonOne(string name)
    {
        return SeasonOneRegex().IsMatch(name);
    }

    [GeneratedRegex("teaser", RegexOptions.IgnoreCase)]
    private static partial Regex TeaserRegex();

    [GeneratedRegex("official\\s+trailer", RegexOptions.IgnoreCase)]
    private static partial Regex OfficialTrailerRegex();

    [GeneratedRegex("season\\s*0?1(?!\\d)", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonOneRegex();
}