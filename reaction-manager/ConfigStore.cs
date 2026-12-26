using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactionManager;

public static class ConfigStore
{
    public const string ReactionsRelPath = "extension-host/reactions.json";
    public const string ReactionsDataRelPath = "extension-host/reactions-data.js";

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static string ToCrlf(string text) =>
        text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");

    /// <summary>Walks up from the given folders looking for the Reels Live repo root.</summary>
    public static string? FindRepoRoot(params string?[] startDirs)
    {
        foreach (var start in startDirs)
        {
            if (string.IsNullOrWhiteSpace(start)) continue;
            var dir = SafeFullPath(start);
            while (dir is not null)
            {
                if (IsRepoRoot(dir)) return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
        }
        return null;
    }

    public static bool IsRepoRoot(string dir) =>
        File.Exists(Path.Combine(dir, "extension-host", "background.js")) &&
        File.Exists(Path.Combine(dir, "extension-host", "reactions.json")) &&
        File.Exists(Path.Combine(dir, "extension-host", "manifest.json"));

    private static string? SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch { return null; }
    }

    public static string HostDir(string repoRoot) => Path.Combine(repoRoot, "extension-host");

    public static string ResolveExtensionPath(string repoRoot, string extensionRelativePath) =>
        Path.GetFullPath(Path.Combine(HostDir(repoRoot), extensionRelativePath.Replace('/', Path.DirectorySeparatorChar)));

    public static ReactionsConfig Load(string repoRoot)
    {
        var path = Path.Combine(repoRoot, "extension-host", "reactions.json");
        if (!File.Exists(path))
            throw new FileNotFoundException("reactions.json não encontrado em extension-host/.", path);
        var json = File.ReadAllText(path, Encoding.UTF8);
        var cfg = JsonSerializer.Deserialize<ReactionsConfig>(json, ReadOptions) ?? new ReactionsConfig();
        Normalize(cfg);
        return cfg;
    }

    public static void Normalize(ReactionsConfig cfg)
    {
        cfg.Version = 1;
        cfg.Reactions ??= new List<ReactionDef>();
        cfg.Reactions.RemoveAll(r => r is null);
        foreach (var r in cfg.Reactions) NormalizeReaction(r);
        cfg.ProMax ??= new ProMaxConfig();
        cfg.ProMax.Alarm = NormalizeSpecialSlot(cfg.ProMax.Alarm, SpecialMediaDefaults.ProMaxAlarmPath, SpecialMediaDefaults.ProMaxAlarmMime);
        cfg.ProMax.Alert = NormalizeSpecialSlot(cfg.ProMax.Alert, SpecialMediaDefaults.ProMaxAlertPath, SpecialMediaDefaults.ProMaxAlertMime);
        cfg.ProMax.Art = NormalizeSpecialSlot(cfg.ProMax.Art, SpecialMediaDefaults.ProMaxArtPath, SpecialMediaDefaults.ProMaxArtMime);
        cfg.ProMax.VolumePct = Math.Clamp(cfg.ProMax.VolumePct, SpecialMediaDefaults.MinVolumePct, SpecialMediaDefaults.MaxVolumePct);
        cfg.Gustavo ??= new GustavoConfig();
        cfg.Gustavo.Vid1 = NormalizeSpecialSlot(cfg.Gustavo.Vid1, SpecialMediaDefaults.GustavoVid1Path, SpecialMediaDefaults.GustavoVid1Mime);
        cfg.Gustavo.Vid2 = NormalizeSpecialSlot(cfg.Gustavo.Vid2, SpecialMediaDefaults.GustavoVid2Path, SpecialMediaDefaults.GustavoVid2Mime);
        cfg.Gustavo.Art = NormalizeSpecialSlot(cfg.Gustavo.Art, SpecialMediaDefaults.GustavoArtPath, SpecialMediaDefaults.GustavoArtMime);
        cfg.Gustavo.VolumePct = Math.Clamp(cfg.Gustavo.VolumePct, SpecialMediaDefaults.MinVolumePct, SpecialMediaDefaults.MaxVolumePct);
        if (cfg.Overlay is not null)
        {
            cfg.Overlay.Image ??= new MediaRef();
            cfg.Overlay.Image.Path = (cfg.Overlay.Image.Path ?? "").Replace('\\', '/');
            cfg.Overlay.Image.Mime ??= "";
            if (cfg.Overlay.SizePct <= 0) cfg.Overlay.SizePct = 100;
            cfg.Overlay.SizePct = Math.Clamp(cfg.Overlay.SizePct, 5, 100);
            if (cfg.Overlay.OpacityPct <= 0) cfg.Overlay.OpacityPct = 100;
            cfg.Overlay.OpacityPct = Math.Clamp(cfg.Overlay.OpacityPct, 1, 100);
            if (string.IsNullOrWhiteSpace(cfg.Overlay.Image.Path)) cfg.Overlay = null;
        }
    }

    private static MediaRef NormalizeSpecialSlot(MediaRef? slot, string defaultPath, string defaultMime)
    {
        if (slot is null) return new MediaRef { Path = defaultPath, Mime = defaultMime };
        slot.Path = (slot.Path ?? "").Trim().Replace('\\', '/');
        slot.Mime ??= "";
        if (slot.Path.Length == 0)
        {
            slot.Path = defaultPath;
            slot.Mime = defaultMime;
        }
        else if (string.IsNullOrWhiteSpace(slot.Mime))
        {
            slot.Mime = ReactionTypes.MimeFor(slot.Path) ?? defaultMime;
        }
        return slot;
    }

    public static void NormalizeReaction(ReactionDef r)
    {
        r.Id = (r.Id ?? "").Trim();
        r.Label = (r.Label ?? "").Trim();

        // Migrate old configs where durationMs was both the visual runtime and
        // the audio cap, and imageFadeMs was the early image fade (jade alert):
        // image/video duration inherits imageFadeMs first, audio inherits durationMs.
        if (!r.HasExplicitVisualDuration)
        {
            if (r.ImageFadeMs is > 0) r.VisualDurationMs = r.ImageFadeMs.Value;
            else if (r.DurationMs is > 0) r.VisualDurationMs = r.DurationMs.Value;
            else r.VisualDurationMs = ReactionTypes.DefaultVisualDurationMs;
        }
        if (!r.HasExplicitAudioDuration)
        {
            if (r.DurationMs is > 0) r.AudioDurationMs = r.DurationMs.Value;
            else r.AudioDurationMs = ReactionTypes.DefaultAudioDurationMs;
        }
        if (r.VisualDurationMs <= 0) r.VisualDurationMs = ReactionTypes.DefaultVisualDurationMs;
        if (r.AudioDurationMs <= 0) r.AudioDurationMs = ReactionTypes.DefaultAudioDurationMs;
        r.DurationMs = null;
        r.ImageFadeMs = null;

        r.TransparencyPct = Math.Clamp(r.TransparencyPct, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
        r.Mp3VolumePct = Math.Clamp(r.Mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);

        // Audio MP3 (optional).
        if (r.Audio is not null)
        {
            r.Audio.Path = (r.Audio.Path ?? "").Trim().Replace('\\', '/');
            r.Audio.Mime ??= "";
            if (r.Audio.Path.Length == 0) r.Audio = null;
            else if (string.IsNullOrWhiteSpace(r.Audio.Mime)) r.Audio.Mime = ReactionTypes.MimeFor(r.Audio.Path) ?? "";
        }

        // Multi-media list. Legacy configs had a single `image` and/or `video`
        // plus a reaction-level `sizePct` and `videoMuted`; those migrate into
        // the first media item(s) using the old full-screen centered box.
        var media = new List<MediaItem>();
        if (r.Media is not null)
        {
            foreach (var m in r.Media)
            {
                if (m is null) continue;
                if (!string.IsNullOrWhiteSpace(m.Path)) media.Add(m);
            }
        }
        if (media.Count == 0)
        {
            var legacySize = r.SizePct is > 0 ? Math.Clamp(r.SizePct.Value, (int)MediaGeometry.MinSizePct, (int)MediaGeometry.MaxSizePct) : 100;
            // Video sound: explicit choice, persisted for video reactions. Legacy
            // configs without `videoMuted` keep the old rule (muted when there is
            // an MP3). Image/GIF items never carry video sound fields.
            var legacyVideoMuted = r.VideoMuted ?? (r.Audio is not null);
            if (r.Image is not null && !string.IsNullOrWhiteSpace(r.Image.Path))
            {
                media.Add(new MediaItem
                {
                    Path = (r.Image.Path ?? "").Trim().Replace('\\', '/'),
                    Mime = r.Image.Mime ?? "",
                    XPct = MediaGeometry.DefaultXPct,
                    YPct = MediaGeometry.DefaultYPct,
                    WPct = legacySize,
                    HPct = legacySize
                });
            }
            if (r.Video is not null && !string.IsNullOrWhiteSpace(r.Video.Path))
            {
                media.Add(new MediaItem
                {
                    Path = (r.Video.Path ?? "").Trim().Replace('\\', '/'),
                    Mime = r.Video.Mime ?? "",
                    XPct = MediaGeometry.DefaultXPct,
                    YPct = MediaGeometry.DefaultYPct,
                    WPct = legacySize,
                    HPct = legacySize,
                    Muted = legacyVideoMuted,
                    VolumePct = ReactionTypes.DefaultVideoVolumePct
                });
            }
        }

        foreach (var m in media)
        {
            m.Path = (m.Path ?? "").Trim().Replace('\\', '/');
            m.Mime ??= "";
            if (string.IsNullOrWhiteSpace(m.Mime)) m.Mime = ReactionTypes.MimeFor(m.Path) ?? "";
            MediaGeometry.Normalize(m);
            if (ReactionTypes.IsVideoMedia(m))
            {
                // Legacy new-format item without an explicit sound choice keeps
                // the old rule: muted when paired with an MP3, otherwise own sound.
                m.Muted ??= r.Audio is not null;
                m.VolumePct = Math.Clamp(m.VolumePct ?? ReactionTypes.DefaultVideoVolumePct,
                    ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct);
            }
            else
            {
                m.Muted = null;
                m.VolumePct = null;
            }
            // Per-media transparency: explicit value wins, otherwise inherit
            // the reaction-level value (legacy configs).
            if (m.TransparencyPct is int t)
            {
                m.TransparencyPct = Math.Clamp(t, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
            }
            else
            {
                m.TransparencyPct = Math.Clamp(r.TransparencyPct, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
            }
        }
        r.Media = media;

        // Legacy fields are fully migrated now; never write them back.
        r.SizePct = null;
        r.VideoMuted = null;
        r.DurationMs = null;
        r.ImageFadeMs = null;
        r.Image = null;
        r.Video = null;
    }

    public static string SerializeConfigJson(ReactionsConfig cfg)
    {
        var json = JsonSerializer.Serialize(cfg, WriteOptions);
        return ToCrlf(json) + "\r\n";
    }

    public static string BuildDataJs(ReactionsConfig cfg)
    {
        var json = JsonSerializer.Serialize(cfg, WriteOptions);
        var text = "// AUTO-GENERATED by reaction-manager from extension-host/reactions.json. Do not edit by hand.\n" +
                   "globalThis.REELS_REACTIONS_CONFIG = " + json + ";\n";
        return ToCrlf(text);
    }

    public static void WriteText(string fullPath, string text)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(fullPath, text, Utf8NoBom);
    }

    /// <summary>Generates reactions.json + reactions-data.js and regenerates all spectator menus.</summary>
    public static List<string> GenerateOutputs(string repoRoot, ReactionsConfig cfg, Action<string>? log = null)
    {
        Normalize(cfg);
        var changed = new List<string>();
        var jsonText = SerializeConfigJson(cfg);
        var dataText = BuildDataJs(cfg);

        // Precompute the menus first so a file without the markers aborts before
        // anything is written (no half-generated config left on disk).
        var menus = new List<(string FullPath, string RelPath, string Text)>();
        foreach (var target in MenuGenerator.Targets)
        {
            var full = Path.Combine(repoRoot, target.RelPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
                throw new FileNotFoundException($"Arquivo de menu não encontrado: {target.RelPath}", full);
            var current = File.ReadAllText(full, Encoding.UTF8);
            var updated = MenuGenerator.BuildUpdatedFile(current, cfg, target.CssClass, target.RelPath);
            menus.Add((full, target.RelPath, updated));
        }

        WriteText(Path.Combine(repoRoot, "extension-host", "reactions.json"), jsonText);
        changed.Add(ReactionsRelPath);
        log?.Invoke("Gerado extension-host/reactions.json");

        WriteText(Path.Combine(repoRoot, "extension-host", "reactions-data.js"), dataText);
        changed.Add(ReactionsDataRelPath);
        log?.Invoke("Gerado extension-host/reactions-data.js");

        foreach (var (full, relPath, text) in menus)
        {
            WriteText(full, text);
            changed.Add(relPath);
            log?.Invoke($"Menu atualizado: {relPath} ({cfg.Reactions.Count} reação(ões))");
        }
        return changed;
    }

    public static void GenerateOnly(string repoRoot)
    {
        var cfg = Load(repoRoot);
        GenerateOutputs(repoRoot, cfg);
    }
}
