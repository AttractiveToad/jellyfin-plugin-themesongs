using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ThemeSongs.Services
{
    /// <summary>
    /// Scans the library for movies and series and downloads a theme song for each item.
    /// </summary>
    public class ThemeScanService
    {
        /// <summary>
        /// The delay between two downloads to be polite towards YouTube.
        /// </summary>
        private static readonly TimeSpan InterItemDelay = TimeSpan.FromMilliseconds(750);

        private static int _running;

        private readonly ILibraryManager _libraryManager;
        private readonly ThemeDownloader _themeDownloader;
        private readonly ILogger<ThemeScanService> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="ThemeScanService"/> class.
        /// </summary>
        /// <param name="libraryManager">The library manager.</param>
        /// <param name="themeDownloader">The theme downloader.</param>
        /// <param name="logger">The logger instance.</param>
        /// <exception cref="ArgumentNullException">Thrown when a dependency is null.</exception>
        public ThemeScanService(ILibraryManager libraryManager, ThemeDownloader themeDownloader, ILogger<ThemeScanService> logger)
        {
            ArgumentNullException.ThrowIfNull(libraryManager);
            ArgumentNullException.ThrowIfNull(themeDownloader);
            ArgumentNullException.ThrowIfNull(logger);
            _libraryManager = libraryManager;
            _themeDownloader = themeDownloader;
            _logger = logger;
        }

        /// <summary>
        /// Gets a value indicating whether a scan is currently running.
        /// </summary>
        public bool IsBusy => Volatile.Read(ref _running) == 1;

        /// <summary>
        /// Runs the theme song scan.
        /// </summary>
        /// <param name="progress">The progress reporter.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of successfully downloaded theme songs.</returns>
        public async Task<int> RunAsync(IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _running, 1) == 1)
            {
                _logger.LogWarning("Theme song scan is already running, skipping this run");
                return 0;
            }

            try
            {
                return await RunCoreAsync(progress, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref _running, 0);
            }
        }

        private async Task<int> RunCoreAsync(IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var items = GetLibraryItems();
            if (items.Count == 0)
            {
                _logger.LogInformation("No movies or series found, nothing to do");
                return 0;
            }

            _logger.LogInformation("Found {Count} movies/series to process", items.Count);

            var downloaded = 0;
            var skipped = 0;
            var failed = 0;

            for (var i = 0; i < items.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var item = items[i];
                try
                {
                    if (await _themeDownloader.DownloadThemeIfMissingAsync(item, cancellationToken).ConfigureAwait(false))
                    {
                        downloaded++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.LogError(ex, "Error processing {ItemType} {Name}", item.GetType().Name, item.Name);
                }

                progress?.Report((i + 1) * 100.0 / items.Count);

                if (i < items.Count - 1)
                {
                    try
                    {
                        await Task.Delay(InterItemDelay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                }
            }

            _logger.LogInformation(
                "Theme song scan finished: {Downloaded} downloaded, {Skipped} skipped, {Failed} failed",
                downloaded,
                skipped,
                failed);

            return downloaded;
        }

        private IReadOnlyList<BaseItem> GetLibraryItems()
        {
            var query = new InternalItemsQuery
            {
                IncludeItemTypes = new[] { BaseItemKind.Movie, BaseItemKind.Series },
                IsVirtualItem = false,
            };

            return _libraryManager.GetItemList(query) ?? (IReadOnlyList<BaseItem>)Array.Empty<BaseItem>();
        }
    }
}