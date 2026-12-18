using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using Microsoft.Extensions.Logging;
using YoutubeExplode;
using YoutubeExplode.Videos.Streams;

namespace Jellyfin.Plugin.ThemeSongs.Services
{
    /// <summary>
    /// Service for downloading theme songs from YouTube.
    /// </summary>
    public class ThemeDownloader : IDisposable
    {
        /// <summary>
        /// The prefix of the theme song file name.
        /// </summary>
        private const string ThemeFilePrefix = "theme.";

        /// <summary>
        /// The number of download attempts per video.
        /// </summary>
        private const int MaxAttempts = 3;

        /// <summary>
        /// The minimum accepted video duration.
        /// </summary>
        private static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(30);

        /// <summary>
        /// The maximum accepted video duration.
        /// </summary>
        private static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(15);

        private readonly ILogger<ThemeDownloader> _logger;
        private readonly YouTubeSearchService _searchService;
        private readonly YoutubeClient _youtube;

        /// <summary>
        /// Initializes a new instance of the <see cref="ThemeDownloader"/> class.
        /// </summary>
        /// <param name="logger">The logger instance.</param>
        /// <param name="searchService">The YouTube search service.</param>
        /// <exception cref="ArgumentNullException">Thrown when a dependency is null.</exception>
        public ThemeDownloader(ILogger<ThemeDownloader> logger, YouTubeSearchService searchService)
        {
            ArgumentNullException.ThrowIfNull(logger);
            ArgumentNullException.ThrowIfNull(searchService);
            _logger = logger;
            _searchService = searchService;
            _youtube = new YoutubeClient();
        }

        /// <summary>
        /// Downloads the theme song for the given item if no theme song exists yet.
        /// </summary>
        /// <param name="item">The movie or series to process.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns><c>true</c> if a theme song was downloaded, otherwise <c>false</c>.</returns>
        public async Task<bool> DownloadThemeIfMissingAsync(BaseItem item, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(item);

            var folder = GetContainingFolder(item);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                _logger.LogWarning("Skipping {Name}: no valid containing folder", item.Name);
                return false;
            }

            if (HasThemeSong(folder))
            {
                _logger.LogDebug("Theme song already exists for {Name}, skipping", item.Name);
                return false;
            }

            var query = BuildQuery(item);
            _logger.LogInformation("Searching YouTube for theme song of {Name}: {Query}", item.Name, query);

            var results = await _searchService.SearchAsync(query, cancellationToken).ConfigureAwait(false);
            var candidate = SelectBestCandidate(results);
            if (candidate == null)
            {
                _logger.LogWarning("No suitable theme song found for {Name}", item.Name);
                return false;
            }

            _logger.LogInformation(
                "Downloading theme song for {Name} from {VideoId} ({Title}, {Duration})",
                item.Name,
                candidate.VideoId,
                candidate.Title,
                candidate.Duration);

            var path = await DownloadVideoAsync(candidate, folder, cancellationToken).ConfigureAwait(false);
            if (path == null)
            {
                return false;
            }

            _logger.LogInformation("Theme song for {Name} saved to {Path}", item.Name, path);
            return true;
        }

        private static string? GetContainingFolder(BaseItem item)
        {
            try
            {
                return item.ContainingFolderPath;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool HasThemeSong(string folder)
        {
            try
            {
                return Directory.EnumerateFiles(folder, ThemeFilePrefix + "*")
                    .Any(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static string BuildQuery(BaseItem item)
        {
            var name = item.Name ?? string.Empty;

            if (item is Movie movie && movie.ProductionYear > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} ({1}) theme song", name, movie.ProductionYear);
            }

            if (item is Series)
            {
                return name + " opening theme song";
            }

            return name + " theme song";
        }

        private static YouTubeSearchResult? SelectBestCandidate(IReadOnlyList<YouTubeSearchResult> results)
        {
            var plausible = results
                .Where(r => r.Duration >= MinDuration && r.Duration <= MaxDuration)
                .ToList();

            if (plausible.Count == 0)
            {
                return null;
            }

            string[] keywords = { "theme", "opening", "intro", "title", "main" };

            var best = plausible
                .Select(r => new
                {
                    Result = r,
                    Score = keywords.Count(k => r.Title.Contains(k, StringComparison.OrdinalIgnoreCase))
                })
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Result.Duration)
                .First();

            return best.Result;
        }

        private async Task<string?> DownloadVideoAsync(YouTubeSearchResult candidate, string folder, CancellationToken cancellationToken)
        {
            IStreamInfo? stream = null;
            try
            {
                var manifest = await _youtube.Videos.Streams.GetManifestAsync(candidate.VideoId, cancellationToken).ConfigureAwait(false);
                var audioStreams = manifest.GetAudioStreams().ToList();
                if (audioStreams.Count == 0)
                {
                    _logger.LogWarning("No audio streams for {VideoId}", candidate.VideoId);
                    return null;
                }

                // Prefer AAC/M4A for the best compatibility with Jellyfin and other players.
                stream = audioStreams.Where(s => s.Container == Container.Mp4)
                    .OrderByDescending(s => s.Bitrate)
                    .FirstOrDefault()
                    ?? audioStreams.OrderByDescending(s => s.Bitrate).First();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Could not get stream manifest for {VideoId}", candidate.VideoId);
                return null;
            }

            var targetPath = Path.Combine(folder, ThemeFilePrefix + GetExtension(stream));
            var tempPath = targetPath + ".tmp";

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }

                    await _youtube.Videos.Streams.DownloadAsync(stream!, tempPath, null, cancellationToken).ConfigureAwait(false);

                    if (File.Exists(targetPath))
                    {
                        // Another process won the race; keep the existing file.
                        File.Delete(tempPath);
                        return null;
                    }

                    File.Move(tempPath, targetPath);
                    return targetPath;
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested && attempt < MaxAttempts)
                {
                    _logger.LogWarning(ex, "Download attempt {Attempt}/{Max} failed for {VideoId}, retrying", attempt, MaxAttempts, candidate.VideoId);
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Download failed for {VideoId}", candidate.VideoId);
                    TryDelete(tempPath);
                    return null;
                }
            }

            return null;
        }

        private static string GetExtension(IStreamInfo stream)
        {
            // Map audio containers to extensions that Jellyfin treats as audio.
            return stream.Container.Name.ToLowerInvariant() switch
            {
                "mp3" => "mp3",
                "mp4" => "m4a",
                "3gpp" => "m4a",
                _ => "opus"
            };
        }

        /// <summary>
        /// Releases the resources used by the current instance of the <see cref="ThemeDownloader"/> class.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Releases the resources used by the current instance of the <see cref="ThemeDownloader"/> class.
        /// </summary>
        /// <param name="disposing">Set to <c>true</c> to release both managed and unmanaged resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                _youtube.Dispose();
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // Ignore cleanup failures.
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore cleanup failures.
            }
        }
    }
}