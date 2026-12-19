using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ReelsLiveApp.Models;

namespace ReelsLiveApp.Services;

public sealed class TenorGifService
{
    private readonly HttpClient _http;
    private readonly LiveAppOptions _options;
    private readonly string _cacheDir;
    private readonly ILogger<TenorGifService> _logger;
    private readonly SemaphoreSlim _fetchLock = new(1, 1);

    private static readonly Regex OgImageRegex = new(
        @"<meta\s+(?:property|name)=[""'](?:og:image|twitter:image)[""']\s+content=[""'](https://media[^""']+\.gif(?:\?[^""']*)?)[""']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ContentUrlRegex = new(
        @"""contentUrl""\s*:\s*""(https://media[^""']+\.gif)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AnyTenorGifRegex = new(
        @"https://media(?:\d+)?\.tenor\.com/[A-Za-z0-9_/-]+\.gif",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public TenorGifService(
        IHttpClientFactory httpClientFactory,
        IOptions<LiveAppOptions> options,
        IWebHostEnvironment env,
        ILogger<TenorGifService> logger)
    {
        _http = httpClientFactory.CreateClient("Tenor");
        _options = options.Value;
        _logger = logger;
        _cacheDir = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "cache");
        Directory.CreateDirectory(_cacheDir);
    }

    public async Task<(byte[]? Bytes, string ContentType, string? ResolvedUrl)> GetGifAsync(string key, CancellationToken ct)
    {
        var config = _options.TenorGifs.FirstOrDefault(g => g.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (config is null) return (null, "image/gif", null);

        var filePath = Path.Combine(_cacheDir, $"{config.Key}.gif");
        if (File.Exists(filePath))
        {
            var cached = await File.ReadAllBytesAsync(filePath, ct);
            if (cached.Length > 100) return (cached, "image/gif", null);
        }

        await _fetchLock.WaitAsync(ct);
        try
        {
            if (File.Exists(filePath))
            {
                var cached = await File.ReadAllBytesAsync(filePath, ct);
                if (cached.Length > 100) return (cached, "image/gif", null);
            }

            var html = await _http.GetStringAsync(config.PageUrl, ct);
            var directUrl = ExtractDirectGifUrl(html);
            if (string.IsNullOrEmpty(directUrl))
            {
                _logger.LogWarning("Could not locate direct GIF URL on Tenor page {Url}", config.PageUrl);
                return (null, "image/gif", null);
            }

            var bytes = await _http.GetByteArrayAsync(directUrl, ct);
            if (bytes.Length > 100)
            {
                await File.WriteAllBytesAsync(filePath, bytes, ct);
                _logger.LogInformation("Cached Tenor GIF {Key} from {Url} ({Size} bytes)", config.Key, directUrl, bytes.Length);
                return (bytes, "image/gif", directUrl);
            }

            return (null, "image/gif", directUrl);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch Tenor GIF {Key} ({Url})", config.Key, config.PageUrl);
            return (null, "image/gif", null);
        }
        finally
        {
            _fetchLock.Release();
        }
    }

    private static string? ExtractDirectGifUrl(string html)
    {
        var unescaped = html.Replace(@"\u002F", "/").Replace(@"\/", "/");
        var m = ContentUrlRegex.Match(unescaped);
        if (m.Success) return m.Groups[1].Value;

        m = OgImageRegex.Match(unescaped);
        if (m.Success) return m.Groups[1].Value;

        var matches = AnyTenorGifRegex.Matches(unescaped);
        foreach (Match match in matches)
        {
            var url = match.Value;
            // Prefer full GIF over tiny thumbnail
            if (!url.Contains("AAAPo", StringComparison.OrdinalIgnoreCase))
                return url;
        }
        return matches.Count > 0 ? matches[0].Value : null;
    }
}
