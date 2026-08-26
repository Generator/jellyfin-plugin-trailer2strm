# Jellyfin Plugin Trailer2Strm

A [Jellyfin](https://jellyfin.org/) plugin that generates `.strm` files with IMDb trailer URLs for movies and TV series.  
Showing as local trailers compatible with Jellyfin's native trailer support, usable directly in clients without needing to open YouTube or other apps.

> [!WARNING]
> This project was heavily created with AI assistance for personal use, use it at your own risk.

## Features

- **Automatic trailer lookup** — Uses the IMDb ID already present in your Jellyfin item metadata — no extra API keys required
- **`.strm` output** — Writes Jellyfin-standard `movie.trailer.strm` / `tvshow.trailer.strm` files next to your media so trailers show up natively in the UI
- **Smart trailer selection** — Filters to real trailers (teasers excluded), requires "Official Trailer" or season-1 trailers for series, and picks the newest match
- **Quality preference** — Selects the best available playback URL following a quality ladder: 1080p → 720p → 480p → 360p → 240p → AUTO → SD
- **Library filtering** — Process all libraries, only selected ones, or all except selected
- **Item type toggles** — Enable/disable processing of movies and series independently
- **Scheduled scans** — Daily task (3 AM default) manageable from Dashboard → Scheduled Tasks; also runs on library changes
- **Optional `.no_trailer` markers** — Remember items with no trailer found to skip them on future scans

## How It Works

1. The scheduled task (or a library add/update event) scans your libraries
2. For each movie/series with an IMDb ID
3. Videos are filtered:
   - `contentType` must be **Trailer**
   - Name must **not** contain "teaser"
   - Series additionally require the name to match *official trailer* or *season 1*
4. The newest surviving video wins; its best-quality playback URL is written to a `.strm` file

## Output

| Item type | File created | Location |
|-----------|--------------|----------|
| Movie | `movie.trailer.strm` | Next to the movie's media file |
| Series | `tvshow.trailer.strm` | In the series folder |

Each file contains a single line: the signed IMDb CDN playback URL.

> [!NOTE]
> IMDb playback URLs are signed and expire over time. `.strm` files are only written once, so expired URLs are automatically detected during the daily task.  
> Daily tasks rescan the items with trailers, regenerate `.strm` files for expired or missing URLs, and skip items with `.no_trailer` markers.

## Configuration

Dashboard → **Plugins** → **Trailer2Strm**

| Setting | Default | Description |
|---------|---------|-------------|
| Item Types | All enabled | Process movies and/or series |
| Filter Mode | Only Selected | Whether the library list is an include or exclude list |
| Library Filter | empty | Libraries to filter; leave empty to process all |
| API Delay (seconds) | 2 | Delay between IMDb requests to avoid rate limiting |
| Preferred Quality | 1080p | First rung of the quality ladder to try |
| Create `.no_trailer` marker | off | Write a marker when no trailer is found, skipping the item on future scans |

Scheduling is managed from **Dashboard → Scheduled Tasks** → *"Generate Trailer .strm Files"* (daily 3 AM by default).

## Installation

### From Jellyfin Plugin Catalog

1. Open Jellyfin Dashboard → **Plugins** → **Manage Repositories** → **New Repository**
2. **Repository Name**: `Trailer2Strm`
3. **Repository URL**:

   ```
    https://Generator.github.io/jellyfin-plugin-trailer2strm/manifest.json
   ```

4. Go to **Catalog**, search "Trailer2Strm", click **Install**
5. Restart Jellyfin
6. Configure at **Dashboard → Plugins → Trailer2Strm**

### Manual Install

1. Download the latest release zip from [GitHub Releases](../../releases)
2. Extract it into your Jellyfin `plugins` directory. Jellyfin loads plugins from a **versioned** folder, so the DLL must end up at:
   `plugins/Trailer2Strm_<version>/Jellyfin.Plugin.Trailer2Strm.dll`
   (a `meta.json` ships alongside the DLL in the release zip — keep it in the same folder)
3. Restart Jellyfin
4. Navigate to **Dashboard → Plugins → Trailer2Strm** and configure

> [!NOTE]
> If you build from source, the DLL is at `bin/Release/net10.0/Jellyfin.Plugin.Trailer2Strm.dll`.
> Place it in `plugins/Trailer2Strm_<version>/` together with a `meta.json` (name `Trailer2Strm`,
> guid `cda86c4a-cc3b-411a-8244-df7d8186166d`, `targetAbi` `12.0.0.0`, `version` matching the folder).

## Building From Source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

```sh
dotnet build -c Release
```

The plugin DLL is output to `bin/Release/net10.0/Jellyfin.Plugin.Trailer2Strm.dll`.

## Limitations

- Items must have an IMDb ID in their metadata (enabled by default with the IMDb metadata provider)
- Seasons are not processed — only movies and series
- Requires items to live on the filesystem (path-based output); virtual-only libraries won't get `.strm` files
- Some shows may not have official trailers available on IMDb; in that case no `.strm` file is created for that item
