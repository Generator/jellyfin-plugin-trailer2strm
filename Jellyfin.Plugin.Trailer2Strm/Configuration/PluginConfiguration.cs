using System.Xml.Serialization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Trailer2Strm.Configuration;

/// <summary>
/// Filter mode for library filtering.
/// </summary>
public enum FilterMode
{
    /// <summary>
    /// Only include selected libraries.
    /// </summary>
    OnlySelected,

    /// <summary>
    /// Include all libraries except the selected ones.
    /// </summary>
    AllExcept
}

/// <summary>
/// Plugin configuration class.
/// </summary>
[XmlRoot("PluginConfiguration")]
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the library filter (library IDs).</summary>
    [XmlArray("LibraryFilter")]
    [XmlArrayItem("LibraryId")]
    public string[] LibraryFilter { get; set; } = [];

    /// <summary>Gets or sets the library filter mode.</summary>
    [XmlElement("LibraryFilterMode")]
    public FilterMode LibraryFilterMode { get; set; } = FilterMode.OnlySelected;

    /// <summary>Gets or sets a value indicating whether to process movies.</summary>
    [XmlElement("EnableMovies")]
    public bool EnableMovies { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether to process TV shows.</summary>
    [XmlElement("EnableSeries")]
    public bool EnableSeries { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether to create a .no_trailer marker when no trailer is found.</summary>
    [XmlElement("CreateNoTrailerMarker")]
    public bool CreateNoTrailerMarker { get; set; }

    /// <summary>Gets or sets the delay in seconds between IMDb API requests.</summary>
    [XmlElement("ApiDelaySeconds")]
    public int ApiDelaySeconds { get; set; } = 2;

    /// <summary>
    /// Gets or sets how many hours before a trailer URL's expiry it should be refreshed.
    /// Set to 0 to disable expiry-based refresh (existing strms are never rewritten).
    /// </summary>
    [XmlElement("RefreshTrailerBeforeExpiryHours")]
    public int RefreshTrailerBeforeExpiryHours { get; set; } = 48;

    /// <summary>Gets or sets the preferred trailer quality.</summary>
    [XmlElement("Quality")]
    public string Quality { get; set; } = "1080p";

    /// <summary>Gets or sets the output filename suffix (e.g. "trailer" produces movie.trailer.strm).</summary>
    [XmlElement("Output")]
    public string Output { get; set; } = "trailer";
}