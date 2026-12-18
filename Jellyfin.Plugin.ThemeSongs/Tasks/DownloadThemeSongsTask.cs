using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ThemeSongs.Services;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ThemeSongs.Tasks
{
    /// <summary>
    /// Scheduled task for downloading missing theme songs for movies and shows.
    /// </summary>
    public class DownloadThemeSongsTask : IScheduledTask
    {
        private readonly ThemeScanService _scanService;
        private readonly ILogger<DownloadThemeSongsTask> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="DownloadThemeSongsTask"/> class.
        /// </summary>
        /// <param name="scanService">The theme scan service.</param>
        /// <param name="logger">The logger instance.</param>
        /// <exception cref="ArgumentNullException">Thrown when a dependency is null.</exception>
        public DownloadThemeSongsTask(ThemeScanService scanService, ILogger<DownloadThemeSongsTask> logger)
        {
            ArgumentNullException.ThrowIfNull(scanService);
            ArgumentNullException.ThrowIfNull(logger);
            _scanService = scanService;
            _logger = logger;
        }

        /// <summary>
        /// Gets the task name.
        /// </summary>
        public string Name => "Download Missing Theme Songs";

        /// <summary>
        /// Gets the task key identifier.
        /// </summary>
        public string Key => "DownloadMissingThemeSongs";

        /// <summary>
        /// Gets the task description.
        /// </summary>
        public string Description => "Downloads missing theme songs for movies and shows from YouTube.";

        /// <summary>
        /// Gets the task category.
        /// </summary>
        public string Category => "Theme Songs";

        /// <summary>
        /// Executes the scheduled task to download missing theme songs.
        /// </summary>
        /// <param name="progress">Progress reporter for the task.</param>
        /// <param name="cancellationToken">Cancellation token for the operation.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        {
            _logger.LogInformation("Theme Songs task started.");
            await _scanService.RunAsync(progress, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Theme Songs task finished.");
        }

        /// <summary>
        /// Gets the default triggers for this scheduled task.
        /// </summary>
        /// <returns>Collection of default task triggers.</returns>
        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            yield return new TaskTriggerInfo
            {
                Type = TaskTriggerInfo.TriggerInterval,
                IntervalTicks = TimeSpan.FromHours(12).Ticks
            };
        }
    }
}