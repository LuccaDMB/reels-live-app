using System.Globalization;
using System.Text;

namespace ReactionManager;

public static class ReactionTypes
{
    // Defaults for the separate image/video and audio durations (5 s each).
    public const int DefaultVisualDurationMs = 5000;
    public const int DefaultAudioDurationMs = 5000;
    public const long MaxFileBytes = 85L * 1024 * 1024;

    // 0 = fully opaque, 60 = legacy look (40% opacity), 90 = almost invisible.
    public const int DefaultTransparencyPct = 60;
    public const int MinTransparencyPct = 0;
    public const int MaxTransparencyPct = 90;

    // MP3 volume percentage (0 = muted MP3, 100 = full volume).
    public const int DefaultMp3VolumePct = 100;
    public const int MinMp3VolumePct = 0;
    public const int MaxMp3VolumePct = 100;

    // Video (own sound) volume percentage, per media item (0 = silent, 100 = full).
    public const int DefaultVideoVolumePct = 100;
    public const int MinVideoVolumePct = 0;
    public const int MaxVideoVolumePct = 100;

    // A reaction is any mix of images/GIFs/videos ("Imagem/Vídeo") with an optional MP3.
    public static string DisplayName(bool hasAudio) => hasAudio ? "Imagem/Vídeo + MP3" : "Imagem/Vídeo";

    public static bool IsVideoMedia(MediaItem m) =>
        m.IsVideo;

    // Compact summary for list columns, e.g. "1 imagem/GIF, 1 vídeo" or
    // "2 imagens, 1 GIF, 2 vídeos" for the manager.
    public static string MediaSummary(ReactionDef r)
    {
        var list = r.Media ?? new List<MediaItem>();
        var videos = list.Count(m => IsVideoMedia(m));
        var gifs = list.Count(m => !IsVideoMedia(m) && Path.GetExtension(m.Path ?? "").Equals(".gif", StringComparison.OrdinalIgnoreCase));
        var images = list.Count - videos - gifs;
        var parts = new List<string>();
        if (images > 0) parts.Add(images + (images == 1 ? " imagem" : " imagens"));
        if (gifs > 0) parts.Add(gifs + (gifs == 1 ? " GIF" : " GIFs"));
        if (videos > 0) parts.Add(videos + (videos == 1 ? " vídeo" : " vídeos"));
        return parts.Count == 0 ? "sem mídia" : string.Join(", ", parts);
    }

    // `videoMuted` is the user's choice for the video's own sound: true = muted
    // (loops silently), false = plays its own sound; MP3 is independent.
    public static string Description(bool hasVideo, bool hasAudio, bool videoMuted)
    {
        if (hasVideo && videoMuted && hasAudio)
            return "O vídeo fica mudo e em loop enquanto o MP3 toca; o vídeo (e o overlay) fica na tela até a duração imagem/vídeo e o MP3 toca até a duração áudio.";
        if (hasVideo && !videoMuted && hasAudio)
            return "O vídeo toca com o próprio som (sem loop) e o MP3 toca junto; o vídeo (e o overlay) fica na tela até a duração imagem/vídeo (ou até o vídeo terminar) e o MP3 toca até a duração áudio.";
        if (hasVideo && videoMuted)
            return "O vídeo fica mudo e em loop (sem som) até a duração imagem/vídeo, junto com o overlay.";
        if (hasVideo)
            return "O vídeo toca com o próprio som e some quando termina ou no fim da duração imagem/vídeo.";
        if (hasAudio)
            return "A imagem ou GIF fica na tela (junto com o overlay) até a duração imagem/vídeo; o MP3 toca até a duração áudio e pode continuar depois.";
        return "A imagem ou GIF fica na tela (junto com o overlay) até a duração imagem/vídeo.";
    }

    public static string? MimeFor(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".mp4" => "video/mp4",
            ".m4v" => "video/x-m4v",
            ".webm" => "video/webm",
            ".mov" => "video/quicktime",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            ".mp3" => "audio/mpeg",
            ".m4a" => "audio/mp4",
            ".wav" => "audio/wav",
            ".ogg" => "audio/ogg",
            ".oga" => "audio/ogg",
            _ => null
        };
    }

    public static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";
    }

    public static bool IsVideoFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".mp4" or ".webm" or ".mov" or ".m4v";
    }

    public static bool IsMp3File(string path) =>
        Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase);

    // Summary for the manager list: one value when all media share it,
    // "variada a-b%" when they differ (per-media transparency).
    public static string TransparencySummary(ReactionDef r)
    {
        var list = r.Media ?? new List<MediaItem>();
        var values = new HashSet<int>();
        foreach (var m in list) values.Add(m.TransparencyPct ?? r.TransparencyPct);
        if (values.Count == 0) return r.TransparencyPct + "%";
        if (values.Count == 1) return values.First() + "%";
        return "variada " + values.Min() + "–" + values.Max() + "%";
    }

    public static string FormatDuration(int durationMs)
    {
        var seconds = durationMs / 1000.0;
        return seconds.ToString("0.##", new CultureInfo("pt-BR")) + " s";
    }
}

public static class Slug
{
    public static string FromLabel(string label)
    {
        var normalized = label.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        var lastDash = true;
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(ch);
            if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
            {
                sb.Append(lower);
                lastDash = false;
            }
            else if (!lastDash)
            {
                sb.Append('-');
                lastDash = true;
            }
        }
        var s = sb.ToString().Trim('-');
        if (s.Length > 40) s = s[..40].Trim('-');
        return s.Length == 0 ? "reacao" : s;
    }

    public static string Unique(string baseId, ISet<string> usedIds)
    {
        if (!usedIds.Contains(baseId)) return baseId;
        for (var n = 2; ; n++)
        {
            var candidate = $"{baseId}-{n}";
            if (!usedIds.Contains(candidate)) return candidate;
        }
    }
}
