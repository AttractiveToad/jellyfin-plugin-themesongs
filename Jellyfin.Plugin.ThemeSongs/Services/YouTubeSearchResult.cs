using System;

namespace Jellyfin.Plugin.ThemeSongs.Services
{
    /// <summary>
    /// Represents a single YouTube search result.
    /// </summary>
    public class YouTubeSearchResult
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="YouTubeSearchResult"/> class.
        /// </summary>
        /// <param name="videoId">The YouTube video id.</param>
        /// <param name="title">The video title.</param>
        /// <param name="duration">The video duration.</param>
        public YouTubeSearchResult(string videoId, string title, TimeSpan duration)
        {
            VideoId = videoId;
            Title = title;
            Duration = duration;
        }

        /// <summary>
        /// Gets the YouTube video id.
        /// </summary>
        public string VideoId { get; }

        /// <summary>
        /// Gets the video title.
        /// </summary>
        public string Title { get; }

        /// <summary>
        /// Gets the video duration.
        /// </summary>
        public TimeSpan Duration { get; }
    }
}