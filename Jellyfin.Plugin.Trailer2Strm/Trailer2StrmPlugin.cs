using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Trailer2Strm;

/// <summary>
/// The Trailer2Strm plugin.
/// </summary>
public class Trailer2StrmPlugin : BasePlugin<Configuration.PluginConfiguration>, IHasWebPages
{
    private readonly Guid _id = new("cda86c4a-cc3b-411a-8244-df7d8186166d");

    /// <summary>
    /// Gets the singleton instance.
    /// </summary>
    public static Trailer2StrmPlugin? Instance { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Trailer2StrmPlugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Trailer2StrmPlugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        Name = "Trailer2Strm";
        Description = "Generates .strm files with IMDb trailer URLs for movies and TV shows.";
    }

    /// <inheritdoc />
    public override Guid Id => _id;

    /// <inheritdoc />
    public override string Name { get; }

    /// <inheritdoc />
    public override string Description { get; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EnableInMainMenu = true,
                EmbeddedResourcePath = "Jellyfin.Plugin.Trailer2Strm.Jellyfin.Plugin.Trailer2Strm.Configuration.Web.config.html"
            },
            new PluginPageInfo
            {
                Name = $"{Name}.js",
                EmbeddedResourcePath = "Jellyfin.Plugin.Trailer2Strm.Jellyfin.Plugin.Trailer2Strm.Configuration.Web.config.js"
            }
        };
    }
}