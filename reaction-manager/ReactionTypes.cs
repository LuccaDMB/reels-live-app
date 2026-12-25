using System.Globalization;
using System.Text;

namespace ReactionManager;

public static class ReactionTypes
{
    public const string Video = "video";
    public const string Gif = "gif";
    public const string Image = "image";
    public const string MutedVideoMp3 = "muted-video-mp3";
    public const string ImageMp3 = "image-mp3";

    public static readonly string[] All = { Video, Gif, Image, MutedVideoMp3, ImageMp3 };

    // Max runtime / audio cap for legacy entries whose durationMs was omitted.
    public const int DefaultDurationMs = 3000;
    public const long MaxFileBytes = 85L * 1024 * 1024;

    // 0 = fully opaque, 60 = legacy look (40% opacity), 90 = almost invisible.
    public const int DefaultTransparencyPct = 60;
    public const int MinTransparencyPct = 0;
    public const int MaxTransparencyPct = 90;

    public static bool IsValid(string? type) => type is not null && Array.IndexOf(All, type) >= 0;

    public static bool NeedsImage(string? type) => type is Gif or Image or ImageMp3;
    public static bool NeedsVideo(string? type) => type is Video or MutedVideoMp3;

    // Image+MP3 always needs an audio file. Muted video may carry an optional MP3
    // (without one it is a silent looping video).
    public static bool NeedsAudio(string? type) => type is ImageMp3;
    public static bool SupportsAudio(string? type) => type is MutedVideoMp3 or ImageMp3;

    public static string DisplayName(string? type, bool hasAudio = true) => type switch
    {
        Video => "Vídeo",
        Gif => "GIF",
        Image => "Imagem",
        MutedVideoMp3 => hasAudio ? "Vídeo mudo + MP3" : "Vídeo mudo",
        ImageMp3 => "Imagem + MP3",
        _ => type ?? "(desconhecido)"
    };

    public static string Description(string? type, bool hasAudio = true) => type switch
    {
        Video => "O vídeo toca uma vez com o próprio som; some quando termina ou no tempo máximo.",
        Gif => "GIF sem som; fica na tela até o tempo máximo configurado.",
        Image => "Imagem sem som; fica na tela até o tempo máximo configurado.",
        MutedVideoMp3 => hasAudio
            ? "Vídeo mudo em loop + MP3 em outro canal; some quando o MP3 termina ou no tempo máximo."
            : "Vídeo mudo em loop (sem áudio); some no tempo máximo configurado.",
        ImageMp3 => "Imagem ou GIF + MP3 em outro canal; some quando o MP3 termina ou no tempo máximo.",
        _ => ""
    };

    public static string? MimeFor(string filePath)
    {
        var ext = System.IO.Path.GetExtension(filePath).ToLowerInvariant();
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
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";
    }

    public static string FormatDuration(int durationMs)
    {
        var seconds = durationMs / 1000.0;
        return seconds.ToString("0.##", new CultureInfo("pt-BR")) + " s";
    }

    public static string TypeFromMedia(string? currentType, MediaRef? image, MediaRef? video, MediaRef? audio)
    {
        if (IsValid(currentType)) return currentType!;
        if (video is not null && audio is not null) return MutedVideoMp3;
        if (video is not null) return Video;
        if (image is not null && audio is not null) return ImageMp3;
        if (image is not null && System.IO.Path.GetExtension(image.Path).Equals(".gif", StringComparison.OrdinalIgnoreCase)) return Gif;
        return Image;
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
