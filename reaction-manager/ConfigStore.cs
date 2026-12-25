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

    public static void NormalizeReaction(ReactionDef r)
    {
        r.Id = (r.Id ?? "").Trim();
        r.Label = (r.Label ?? "").Trim();
        if (r.SizePct <= 0) r.SizePct = 100;
        r.SizePct = Math.Clamp(r.SizePct, 5, 100);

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
        // Video sound: explicit choice, persisted for video reactions. Legacy
        // configs without `videoMuted` keep the old rule (muted when there is
        // an MP3). Image/GIF reactions have no video and omit the field.
        if (r.Video is not null) r.VideoMuted ??= r.Audio is not null;
        else r.VideoMuted = null;
        r.Mp3VolumePct = Math.Clamp(r.Mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        if (r.Image is not null) { r.Image.Path = (r.Image.Path ?? "").Replace('\\', '/'); r.Image.Mime ??= ""; }
        if (r.Video is not null) { r.Video.Path = (r.Video.Path ?? "").Replace('\\', '/'); r.Video.Mime ??= ""; }
        if (r.Audio is not null) { r.Audio.Path = (r.Audio.Path ?? "").Replace('\\', '/'); r.Audio.Mime ??= ""; }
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
