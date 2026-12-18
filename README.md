# Jellyfin Plugin Theme Songs

This plugin enhances your Jellyfin experience by automatically downloading theme songs for movies and TV series from YouTube.

## Features

- Searches YouTube for the theme song / opening title of each movie and series
- Saves the result as `theme.m4a` (fallback: `theme.mp3` / `theme.opus`) next to the media file
- Skips items that already have a theme song, so repeat runs are safe
- Runs automatically every 12 hours as a scheduled task, or manually from the dashboard
- Audio-only files, so your video library stays clean

## Requirements

- Jellyfin Server 10.10.0 or later

## Installation

### Installation via Repository URL

1. Open your Jellyfin Admin Dashboard
2. Navigate to **Dashboard** > **Plugins** > **Repositories**
3. Click **Add Repository**
4. Enter the following details:
   - **Repository Name**: Theme Songs Plugin
   - **Repository URL**: `https://raw.githubusercontent.com/AttractiveToad/jellyfin-plugin-themesongs/main/manifest.json`
5. Click **Save**
6. Go to **Dashboard** > **Plugins** > **Catalog**
7. Find "Theme Songs" in the plugin catalog
8. Click **Install**
9. Restart your Jellyfin server

## Usage

After installation:

1. Go to **Dashboard** > **Plugins** > **Theme Songs**
2. Click **Start Download** to trigger a manual library scan.

The plugin also scans your library automatically every 12 hours
(**Dashboard** > **Scheduled Tasks** > *Download Missing Theme Songs*).

Files are written next to the media they belong to, e.g.:

```
Movies/Inception (2010)/Inception (2010).mkv
Movies/Inception (2010)/theme.m4a
```

Because the theme files use audio extensions, Jellyfin does not treat
them as extra movies or series.

### Manual trigger via API

Administrators can also start a scan with:

```
POST /ThemeSongs/DownloadThemeSongs
```

The endpoint requires an authenticated administrator session and returns
`409 Conflict` if a download is already running.

## How it works

1. The plugin collects all movies and series from your libraries.
2. For each item without a theme song it searches YouTube
   (e.g. `Inception (2010) theme song`, `<series name> opening theme song`).
3. It picks a plausible result (duration between 30 seconds and 15 minutes,
   title matches such as "theme", "opening", "intro", "main title").
4. The best audio stream is downloaded and stored atomically as `theme.<ext>`.

Search results depend on what is available on YouTube; for obscure titles
no match may be found. Failed items are logged and retried on the next run.

## License

MIT