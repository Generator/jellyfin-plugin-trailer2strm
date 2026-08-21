using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Trailer2Strm.Services;

/// <summary>
/// A trailer video from the IMDb video gallery.
/// </summary>
public class Trailer
{
    /// <summary>Gets or sets the IMDb video id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the trailer name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the site the trailer is hosted on.</summary>
    public string Site { get; set; } = "IMDb";

    /// <summary>Gets or sets the content type (e.g. "Trailer").</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the trailer is official.</summary>
    public bool Official { get; set; } = true;

    /// <summary>Gets or sets the published date.</summary>
    public DateTime PublishedAt { get; set; }

    /// <summary>Gets the playback URLs keyed by quality (e.g. "1080p").</summary>
    public Dictionary<string, string> Playback { get; } = new(StringComparer.Ordinal);
}