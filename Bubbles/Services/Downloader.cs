using Serilog;
using Spectre.Console;

namespace Bubbles.Services
{
    public class Downloader : IDisposable
    {
        private readonly HttpClient _http;

        public Downloader()
        {
            _http = new HttpClient();
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; bubbles/1.0)");
            _http.Timeout = TimeSpan.FromSeconds(30);
        }

        public async Task DownloadAsync(string input, string output)
        {
            var (manifest, baseUrl) = await ReadManifestAsync(input);
            var (segments, segBase) = await ResolveSegmentsAsync(manifest, baseUrl);

            if (segments.Count > 0)
            {
                await WriteSegmentsAsync(segments, segBase, output);
                return;
            }

            Log.Warning("No segments found");
        }

        private async Task<(string content, string baseUrl)> ReadManifestAsync(string url)
        {
            Log.Debug("Fetching manifest {Url}", url);

            string text = await _http.GetStringAsync(url);

            var uri = new Uri(url);
            var baseUri = new Uri(uri, ".");

            return (text, baseUri.ToString());
        }

        private async Task<(List<string> segments, string segmentBase)> ResolveSegmentsAsync(string content, string baseUrl)
        {
            var lines = ParseLines(content);

            if (IsMasterPlaylist(lines))
                return await ResolveMasterPlaylistAsync(lines, baseUrl);

            return ResolveMediaPlaylist(lines, baseUrl);
        }

        private async Task<(List<string> segments, string segmentBase)> ResolveMasterPlaylistAsync(string[] lines, string baseUrl)
        {
            string variantUrl;

            var bestRes = GetBestVariant(lines);

            if (bestRes is not null && bestRes.Value.Width > 0)
            {
                Log.Information("Selected variant: {Uri} ({W}x{H})",
                    bestRes.Value.Uri,
                    bestRes.Value.Width,
                    bestRes.Value.Height);

                variantUrl = MakeAbsolute(bestRes.Value.Uri, baseUrl);
            }
            else
            {
                var variants = ParseVariants(lines);
                var best = variants.OrderByDescending(v => v.Bandwidth).First();

                Log.Information("Fallback variant: {Uri} (bandwidth={Bw})",
                    best.Uri,
                    best.Bandwidth);

                variantUrl = MakeAbsolute(best.Uri, baseUrl);
            }

            var (variantContent, variantBase) = await ReadManifestAsync(variantUrl);
            return await ResolveSegmentsAsync(variantContent, variantBase);
        }

        private static (List<string> segments, string segmentBase) ResolveMediaPlaylist(string[] lines, string baseUrl)
        {
            var segments = lines
                .Where(l => !l.StartsWith('#') && !string.IsNullOrWhiteSpace(l))
                .ToList();

            Log.Information("{Count} segment(s) found", segments.Count);

            return (segments, baseUrl);
        }

        private async Task WriteSegmentsAsync(List<string> segments, string segBase, string output)
        {
            long totalBytes = 0;

            await using var outStream = new FileStream(
                output, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);

            await AnsiConsole.Progress()
                .StartAsync(async ctx =>
                {
                    var task = ctx.AddTask("[green]Downloading segments[/]", maxValue: segments.Count);

                    for (int i = 0; i < segments.Count; i++)
                    {
                        task.Description = $"[green]Segment {i + 1}/{segments.Count}[/]";

                        var data = await FetchSegmentAsync(segments[i], segBase);

                        await outStream.WriteAsync(data);
                        totalBytes += data.Length;

                        task.Increment(1);
                    }
                });

            Log.Information("Done: {Output} ({Mb:F2} MB)", output, totalBytes / 1_048_576.0);
        }

        private async Task<byte[]> FetchSegmentAsync(string uri, string baseUrl)
        {
            string absolute = MakeAbsolute(uri, baseUrl);
            return await _http.GetByteArrayAsync(absolute);
        }

        private static string[] ParseLines(string content)
        {
            return content
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .ToArray();
        }

        private static bool IsMasterPlaylist(string[] lines)
        {
            return lines.Any(l => l.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase));
        }

        private static List<(long Bandwidth, string Uri)> ParseVariants(string[] lines)
        {
            var variants = new List<(long, string)>();

            for (int i = 0; i < lines.Length - 1; i++)
            {
                if (!lines[i].StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
                    continue;

                long bw = 0;

                var bwToken = lines[i]
                    .Split(',')
                    .FirstOrDefault(t => t.TrimStart().StartsWith("BANDWIDTH=", StringComparison.OrdinalIgnoreCase));

                if (bwToken is not null)
                    long.TryParse(bwToken.Split('=')[1], out bw);

                variants.Add((bw, lines[i + 1]));
            }

            return variants;
        }

        private static (int Width, int Height, string Uri)? GetBestVariant(string[] lines)
        {
            (int Width, int Height, string Uri)? best = null;

            for (int i = 0; i < lines.Length - 1; i++)
            {
                if (!lines[i].StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
                    continue;

                int width = 0;
                int height = 0;

                var resToken = lines[i]
                    .Split(',')
                    .FirstOrDefault(t => t.TrimStart().StartsWith("RESOLUTION=", StringComparison.OrdinalIgnoreCase));

                if (resToken is not null)
                {
                    var res = resToken.Split('=')[1].Split('x');

                    if (res.Length == 2)
                    {
                        int.TryParse(res[0], out width);
                        int.TryParse(res[1], out height);
                    }
                }

                var uri = lines[i + 1];

                if (best is null || (width * height) > (best.Value.Width * best.Value.Height))
                    best = (width, height, uri);
            }

            return best;
        }

        private static string MakeAbsolute(string uri, string baseUrl)
        {
            if (IsHttp(uri)) return uri;
            return new Uri(new Uri(baseUrl), uri).ToString();
        }

        private static bool IsHttp(string s)
        {
            return s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose() => _http.Dispose();
    }
}