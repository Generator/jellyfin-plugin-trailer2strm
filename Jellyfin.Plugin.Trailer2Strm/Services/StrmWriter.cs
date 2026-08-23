using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// Writes .strm files and optional .no_trailer markers.
/// </summary>
public partial class StrmWriter
{
    /// <summary>
    /// Checks whether processing should be skipped for a strm path.
    /// </summary>
    /// <param name="strmPath">The target .strm file path.</param>
    /// <param name="createNoTrailerMarker">Whether the .no_trailer marker is enabled.</param>
    /// <param name="refreshBeforeExpiryHours">
    /// When greater than zero, an existing strm whose IMDb URL expires within this many hours
    /// is treated as not skipped (so it gets refreshed). Zero disables expiry-based refresh.
    /// </param>
    /// <returns>True if the item should be skipped.</returns>
    public bool ShouldSkip(string strmPath, bool createNoTrailerMarker, int refreshBeforeExpiryHours)
    {
        if (!File.Exists(strmPath))
        {
            // No strm yet — process unless a .no_trailer marker exists and markers are enabled.
            if (createNoTrailerMarker)
            {
                var markerPath = GetMarkerPath(strmPath);
                return File.Exists(markerPath);
            }

            return false;
        }

        // File exists. If expiry-based refresh is disabled, keep the original behaviour
        // and never rewrite an existing strm.
        if (refreshBeforeExpiryHours <= 0)
        {
            return true;
        }

        // Parse the Expires= timestamp from the existing URL. If it can't be determined
        // we can't reason about freshness, so skip to avoid unnecessary re-fetches.
        var expiry = TryGetExpiry(ReadUrl(strmPath));
        if (expiry is null)
        {
            return true;
        }

        // Re-fetch when the URL expires within the configured window.
        var threshold = DateTimeOffset.UtcNow.AddHours(refreshBeforeExpiryHours);
        return expiry.Value > threshold;
    }

    /// <summary>
    /// Reads the URL stored in an existing strm file, returning null on failure.
    /// </summary>
    /// <param name="strmPath">The target .strm file path.</param>
    /// <returns>The file contents, or null if it could not be read.</returns>
    private static string? ReadUrl(string strmPath)
    {
        try
        {
            return File.ReadAllText(strmPath);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts the IMDb signed-URL expiry (Unix seconds) from a trailer URL, if present.
    /// </summary>
    /// <param name="url">The trailer URL.</param>
    /// <returns>The expiry as a <see cref="DateTimeOffset"/>, or null if absent/unparseable.</returns>
    private static DateTimeOffset? TryGetExpiry(string? url)
    {
        if (url is null)
        {
            return null;
        }

        var match = ExpiresRegex().Match(url);
        if (!match.Success ||
            !long.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"[?&]Expires=(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex ExpiresRegex();

    /// <summary>
    /// Writes the trailer URL to a .strm file.
    /// </summary>
    /// <param name="strmPath">The target .strm file path.</param>
    /// <param name="url">The trailer URL.</param>
    public void WriteStrm(string strmPath, string url)
    {
        var dir = Path.GetDirectoryName(strmPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(strmPath, url);
    }

    /// <summary>
    /// Writes a .no_trailer marker next to the strm path, if enabled.
    /// </summary>
    /// <param name="strmPath">The target .strm file path.</param>
    /// <param name="createNoTrailerMarker">Whether the marker should be created.</param>
    public void WriteNoTrailer(string strmPath, bool createNoTrailerMarker)
    {
        if (!createNoTrailerMarker)
        {
            return;
        }

        var markerPath = GetMarkerPath(strmPath);
        var dir = Path.GetDirectoryName(markerPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (!File.Exists(markerPath))
        {
            File.WriteAllText(markerPath, string.Empty);
        }
    }

    private static string GetMarkerPath(string strmPath)
    {
        return strmPath + ".no_trailer";
    }
}