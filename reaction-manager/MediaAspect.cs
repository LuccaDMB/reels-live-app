using System.Collections.Concurrent;

namespace ReactionManager;

/// <summary>
/// Reads a media's real pixel aspect (W/H) without external tools: images
/// via GDI+ (or the Shell thumbnail fallback), videos via the Shell frame.
/// Returns null when the aspect cannot be determined.
/// </summary>
public static class MediaAspect
{
    private static readonly ConcurrentDictionary<string, double?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static double? TryGet(string? path, bool isVideo = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string key;
        try
        {
            key = Path.GetFullPath(path);
            if (!File.Exists(key)) return null;
        }
        catch
        {
            return null;
        }
        return Cache.GetOrAdd(key, _ => Probe(key, isVideo));
    }

    private static double? Probe(string path, bool isVideo)
    {
        try
        {
            if (isVideo) return FromVideo(path);
            return FromImage(path);
        }
        catch
        {
            return null;
        }
    }

    private static double? FromImage(string path)
    {
        var img = ImagePreview.TryLoad(path);
        if (img is not null && img.Width > 0 && img.Height > 0) return img.Width / (double)img.Height;
        var frame = MediaThumbnail.TryGetFrame(path);
        if (frame is not null && frame.Width > 0 && frame.Height > 0) return frame.Width / (double)frame.Height;
        return null;
    }

    private static double? FromVideo(string path)
    {
        var frame = MediaThumbnail.TryGetFrame(path);
        if (frame is not null && frame.Width > 0 && frame.Height > 0) return frame.Width / (double)frame.Height;
        return null;
    }
}
