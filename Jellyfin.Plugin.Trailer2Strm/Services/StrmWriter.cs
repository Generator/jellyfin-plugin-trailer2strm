using System;
using System.IO;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// Writes .strm files and optional .no_trailer markers.
/// </summary>
public class StrmWriter
{
    /// <summary>
    /// Checks whether processing should be skipped for a strm path.
    /// </summary>
    /// <param name="strmPath">The target .strm file path.</param>
    /// <param name="createNoTrailerMarker">Whether the .no_trailer marker is enabled.</param>
    /// <returns>True if the item should be skipped.</returns>
    public bool ShouldSkip(string strmPath, bool createNoTrailerMarker)
    {
        if (File.Exists(strmPath))
        {
            return true;
        }

        if (createNoTrailerMarker)
        {
            var markerPath = GetMarkerPath(strmPath);
            return File.Exists(markerPath);
        }

        return false;
    }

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