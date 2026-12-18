using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ThemeSongs.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ThemeSongs.Controller
{
    /// <summary>
    /// Theme Songs API controller.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("ThemeSongs")]
    public class ThemeSongsController : ControllerBase
    {
        private readonly ThemeScanService _scanService;
        private readonly ILogger<ThemeSongsController> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="ThemeSongsController"/> class.
        /// </summary>
        /// <param name="scanService">The theme scan service.</param>
        /// <param name="logger">The logger instance.</param>
        /// <exception cref="ArgumentNullException">Thrown when a dependency is null.</exception>
        public ThemeSongsController(ThemeScanService scanService, ILogger<ThemeSongsController> logger)
        {
            ArgumentNullException.ThrowIfNull(scanService);
            ArgumentNullException.ThrowIfNull(logger);
            _scanService = scanService;
            _logger = logger;
        }

        /// <summary>
        /// Starts the theme songs download for all movies and series in the library.
        /// </summary>
        /// <returns>A <see cref="IActionResult"/> indicating the operation was accepted.</returns>
        [HttpPost("DownloadThemeSongs")]
        [Authorize(Policy = Policies.RequiresElevation)]
        public IActionResult DownloadThemeSongs()
        {
            if (_scanService.IsBusy)
            {
                _logger.LogWarning("Theme songs download already running, ignoring request");
                return Conflict(new { error = "A theme songs download is already running." });
            }

            _logger.LogInformation("Starting Theme Songs download");
            _ = Task.Run(async () =>
            {
                try
                {
                    await _scanService.RunAsync(null, CancellationToken.None).ConfigureAwait(false);
                    _logger.LogInformation("Theme Songs download completed");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during theme songs download");
                }
            });

            return Accepted(new { message = "Theme songs download started." });
        }
    }
}