using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ThemeSongs.Services
{
    /// <summary>
    /// Searches YouTube for videos using the Innertube search API.
    /// </summary>
    public class YouTubeSearchService
    {
        /// <summary>
        /// The Innertube search endpoint.
        /// </summary>
        private const string SearchUrl = "https://www.youtube.com/youtubei/v1/search?key=AIzaSyAO_FJ2SlqU8Q4STEHLGCilw_Y9_11qcW8";

        /// <summary>
        /// The Innertube client context sent with every search request.
        /// </summary>
        private const string ClientContext = """
            {"context":{"client":{"clientName":"WEB","clientVersion":"2.20250101.00.00","hl":"en","gl":"US"}}}
            """;

        /// <summary>
        /// The shared HTTP client.
        /// </summary>
        private static readonly HttpClient HttpClient = CreateClient();

        /// <summary>
        /// Initializes a new instance of the <see cref="YouTubeSearchService"/> class.
        /// </summary>
        /// <param name="logger">The logger instance.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="logger"/> is null.</exception>
        public YouTubeSearchService(ILogger<YouTubeSearchService> logger)
        {
            ArgumentNullException.ThrowIfNull(logger);
            Logger = logger;
        }

        /// <summary>
        /// Gets the logger instance.
        /// </summary>
        protected ILogger Logger { get; }

        /// <summary>
        /// Searches YouTube for the given query.
        /// </summary>
        /// <param name="query">The search query.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A list of search results; empty when the search failed.</returns>
        public async Task<IReadOnlyList<YouTubeSearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return Array.Empty<YouTubeSearchResult>();
            }

            var body = BuildRequestBody(query);

            using var request = new HttpRequestMessage(HttpMethod.Post, SearchUrl)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };

            string json;
            try
            {
                using var response = await HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "YouTube search request failed for query {Query}", query);
                return Array.Empty<YouTubeSearchResult>();
            }

            try
            {
                return ParseResults(json, query);
            }
            catch (JsonException ex)
            {
                Logger.LogError(ex, "Could not parse YouTube search response for query {Query}", query);
                return Array.Empty<YouTubeSearchResult>();
            }
        }

        private static string BuildRequestBody(string query)
        {
            // Merge the fixed client context with the escaped query.
            var queryJson = EscapeJson(query);
            var context = ClientContext[..^1]; // drop the trailing brace of the context object
            return context + ",\"query\":\"" + queryJson + "\"}";
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(20)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
            return client;
        }

        private List<YouTubeSearchResult> ParseResults(string json, string query)
        {
            var results = new List<YouTubeSearchResult>();

            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("contents", out var contents))
            {
                Logger.LogWarning("No contents in YouTube search response for query {Query}", query);
                return results;
            }

            TraverseForVideoRenderers(contents, results);

            Logger.LogInformation("YouTube search for {Query} returned {Count} results", query, results.Count);
            return results;
        }

        private static void TraverseForVideoRenderers(JsonElement element, List<YouTubeSearchResult> results)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    if (element.TryGetProperty("videoRenderer", out var videoRenderer))
                    {
                        var result = ParseVideoRenderer(videoRenderer);
                        if (result != null)
                        {
                            results.Add(result);
                        }

                        return;
                    }

                    foreach (var property in element.EnumerateObject())
                    {
                        TraverseForVideoRenderers(property.Value, results);
                    }

                    break;

                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray())
                    {
                        TraverseForVideoRenderers(item, results);
                    }

                    break;
            }
        }

        private static YouTubeSearchResult? ParseVideoRenderer(JsonElement videoRenderer)
        {
            if (!videoRenderer.TryGetProperty("videoId", out var videoId) || videoId.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var id = videoId.GetString();
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            var title = string.Empty;
            if (videoRenderer.TryGetProperty("title", out var titleElement) &&
                titleElement.TryGetProperty("runs", out var runs) &&
                runs.ValueKind == JsonValueKind.Array &&
                runs.GetArrayLength() > 0 &&
                runs[0].TryGetProperty("text", out var text))
            {
                title = text.GetString() ?? string.Empty;
            }

            var duration = TimeSpan.Zero;
            if (videoRenderer.TryGetProperty("lengthText", out var lengthText) &&
                lengthText.TryGetProperty("simpleText", out var lengthSimple))
            {
                duration = ParseDuration(lengthSimple.GetString());
            }

            return new YouTubeSearchResult(id, title, duration);
        }

        private static TimeSpan ParseDuration(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return TimeSpan.Zero;
            }

            var parts = value.Split(':');
            try
            {
                return parts.Length switch
                {
                    2 => new TimeSpan(0, int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture)),
                    3 => new TimeSpan(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture)),
                    _ => TimeSpan.Zero
                };
            }
            catch (FormatException)
            {
                return TimeSpan.Zero;
            }
            catch (OverflowException)
            {
                return TimeSpan.Zero;
            }
        }

        private static string EscapeJson(string value)
        {
            var builder = new StringBuilder(value.Length + 16);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\b':
                        builder.Append("\\b");
                        break;
                    case '\f':
                        builder.Append("\\f");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            return builder.ToString();
        }
    }
}
