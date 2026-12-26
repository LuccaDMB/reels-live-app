using System.Text.Json.Serialization;

namespace ReactionManager;

/// <summary>A plain media reference (audio MP3, overlay image, legacy read-only refs).</summary>
public sealed class MediaRef
{
    public string Path { get; set; } = "";
    public string Mime { get; set; } = "";

    public MediaRef Clone() => new() { Path = Path, Mime = Mime };
}

/// <summary>
/// One visual medium of a reaction: an image, GIF or video. A reaction can
/// carry any number of these, in any mix, each with its own placement box.
/// Video items also carry their own sound choice (`Muted`) and volume
/// (`VolumePct`); image/GIF items omit both.
/// </summary>
public sealed class MediaItem
{
    public string Path { get; set; } = "";
    public string Mime { get; set; } = "";

    // Center of the media box and its size, in % of the host viewport.
    public double XPct { get; set; } = MediaGeometry.DefaultXPct;
    public double YPct { get; set; } = MediaGeometry.DefaultYPct;
    public double WPct { get; set; } = MediaGeometry.DefaultWPct;
    public double HPct { get; set; } = MediaGeometry.DefaultHPct;

    // Video only: true = muted (loops silently), false = plays its own sound.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Muted { get; set; }

    // Video only: own volume 0-100 (default 100 = full volume).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? VolumePct { get; set; }

    // Per-media transparency (0-90), independent of the reaction-level value.
    // Null = inherit the reaction's transparency (legacy).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TransparencyPct { get; set; }

    // Unsaved source file picked in the manager; copied into the repo on save.
    // Never serialized.
    [JsonIgnore]
    public string? PendingSource { get; set; }

    [JsonIgnore]
    public bool IsVideo => ReactionTypes.IsVideoFile(Path) || (!string.IsNullOrEmpty(Mime) && Mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase));

    public MediaRef ToRef() => new() { Path = Path, Mime = Mime };

    public MediaItem Clone() => new()
    {
        Path = Path,
        Mime = Mime,
        XPct = XPct,
        YPct = YPct,
        WPct = WPct,
        HPct = HPct,
        Muted = Muted,
        VolumePct = VolumePct,
        TransparencyPct = TransparencyPct,
        PendingSource = PendingSource
    };
}

public sealed class ReactionDef
{
    private int _visualDurationMs = ReactionTypes.DefaultVisualDurationMs;
    private int _audioDurationMs = ReactionTypes.DefaultAudioDurationMs;

    public string Id { get; set; } = "";
    public string Label { get; set; } = "";

    // How long the image/GIF/videos stay on screen (overlay included), default 5 s.
    public int VisualDurationMs
    {
        get => _visualDurationMs;
        set { _visualDurationMs = value; HasExplicitVisualDuration = true; }
    }

    // How long the MP3 may play (max cap), default 5 s; can differ from the visual.
    public int AudioDurationMs
    {
        get => _audioDurationMs;
        set { _audioDurationMs = value; HasExplicitAudioDuration = true; }
    }

    [JsonIgnore] public bool HasExplicitVisualDuration { get; private set; }
    [JsonIgnore] public bool HasExplicitAudioDuration { get; private set; }

    // 0 = fully opaque, 60 = default (40% opacity, the legacy look), 90 = almost invisible.
    public int TransparencyPct { get; set; } = ReactionTypes.DefaultTransparencyPct;

    // MP3 playback volume, 0-100 (default 100 = full volume).
    public int Mp3VolumePct { get; set; } = ReactionTypes.DefaultMp3VolumePct;

    // Any number of images/GIFs/videos, rendered in this order (last = on top).
    public List<MediaItem> Media { get; set; } = new();

    // Optional MP3 (independent from every video's own sound).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Audio { get; set; }

    // ---- Legacy pre-multi-media fields (read from old reactions.json, migrated
    // by ConfigStore.Normalize and never written to new configs). ----
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SizePct { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? VideoMuted { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DurationMs { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ImageFadeMs { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Video { get; set; }

    public ReactionDef Clone() => new()
    {
        Id = Id,
        Label = Label,
        VisualDurationMs = VisualDurationMs,
        AudioDurationMs = AudioDurationMs,
        TransparencyPct = TransparencyPct,
        Mp3VolumePct = Mp3VolumePct,
        Media = (Media ?? new List<MediaItem>()).Where(m => m is not null).Select(m => m.Clone()).ToList(),
        Audio = Audio?.Clone(),
        SizePct = SizePct,
        VideoMuted = VideoMuted,
        DurationMs = DurationMs,
        ImageFadeMs = ImageFadeMs,
        Image = Image?.Clone(),
        Video = Video?.Clone()
    };
}

/// <summary>Default asset paths and limits for PRO MAX and GUSTAVO media.</summary>
public static class SpecialMediaDefaults
{
    public const string ProMaxAlarmPath = "assets/gem-alarm.gif";
    public const string ProMaxAlertPath = "assets/gem-alert.gif";
    public const string ProMaxArtPath = "assets/gem-fanart.gif";
    public const string ProMaxAlarmMime = "image/gif";
    public const string ProMaxAlertMime = "image/gif";
    public const string ProMaxArtMime = "image/gif";

    public const string GustavoVid1Path = "assets/gustavo/1.mp4";
    public const string GustavoVid2Path = "assets/gustavo/2.mp4";
    public const string GustavoArtPath = "assets/gustavo/dog.gif";
    public const string GustavoVid1Mime = "video/mp4";
    public const string GustavoVid2Mime = "video/mp4";
    public const string GustavoArtMime = "image/gif";

    public const int DefaultVolumePct = 100;
    public const int MinVolumePct = 0;
    public const int MaxVolumePct = 100;
}

/// <summary>
/// PRO MAX media + alarm volume. Animations, timers and cooldowns stay fixed in
/// the extension runtime; only the three media slots (alarm card, alert card,
/// flying art — each PNG/JPG/GIF/WEBP/BMP or MP4/WEBM/MOV/M4V) and the alarm
/// volume are configurable.
/// </summary>
public sealed class ProMaxConfig
{
    public MediaRef Alarm { get; set; } = new() { Path = SpecialMediaDefaults.ProMaxAlarmPath, Mime = SpecialMediaDefaults.ProMaxAlarmMime };
    public MediaRef Alert { get; set; } = new() { Path = SpecialMediaDefaults.ProMaxAlertPath, Mime = SpecialMediaDefaults.ProMaxAlertMime };
    public MediaRef Art { get; set; } = new() { Path = SpecialMediaDefaults.ProMaxArtPath, Mime = SpecialMediaDefaults.ProMaxArtMime };

    // Alarm sound (assets/promax-alarm.m4a) volume, 0-100.
    public int VolumePct { get; set; } = SpecialMediaDefaults.DefaultVolumePct;

    public ProMaxConfig Clone() => new()
    {
        Alarm = Alarm?.Clone() ?? new MediaRef(),
        Alert = Alert?.Clone() ?? new MediaRef(),
        Art = Art?.Clone() ?? new MediaRef(),
        VolumePct = VolumePct
    };
}

/// <summary>
/// GUSTAVO media + sound volume. Same idea as PRO MAX: two card slots (played
/// muted in a loop) and the flying art, each image/GIF or video, plus the
/// GUSTAVO sound volume (the sound file itself is fixed).
/// </summary>
public sealed class GustavoConfig
{
    public MediaRef Vid1 { get; set; } = new() { Path = SpecialMediaDefaults.GustavoVid1Path, Mime = SpecialMediaDefaults.GustavoVid1Mime };
    public MediaRef Vid2 { get; set; } = new() { Path = SpecialMediaDefaults.GustavoVid2Path, Mime = SpecialMediaDefaults.GustavoVid2Mime };
    public MediaRef Art { get; set; } = new() { Path = SpecialMediaDefaults.GustavoArtPath, Mime = SpecialMediaDefaults.GustavoArtMime };

    // GUSTAVO sound (assets/gustavo/gustavo-sound.webm) volume, 0-100.
    public int VolumePct { get; set; } = SpecialMediaDefaults.DefaultVolumePct;

    public GustavoConfig Clone() => new()
    {
        Vid1 = Vid1?.Clone() ?? new MediaRef(),
        Vid2 = Vid2?.Clone() ?? new MediaRef(),
        Art = Art?.Clone() ?? new MediaRef(),
        VolumePct = VolumePct
    };
}

/// <summary>Editable PRO MAX + GUSTAVO state in the manager, with pending media sources per slot.</summary>
public sealed class SpecialMediaDraft
{
    public const string ProMaxAlarmKey = "promax.alarm";
    public const string ProMaxAlertKey = "promax.alert";
    public const string ProMaxArtKey = "promax.art";
    public const string GustavoVid1Key = "gustavo.vid1";
    public const string GustavoVid2Key = "gustavo.vid2";
    public const string GustavoArtKey = "gustavo.art";

    public ProMaxConfig ProMax { get; set; } = new();
    public GustavoConfig Gustavo { get; set; } = new();

    // Slot key -> full path of a file picked in the manager, copied into
    // extension-host/assets/reactions/ on save.
    public Dictionary<string, string> PendingSources { get; } = new(StringComparer.OrdinalIgnoreCase);

    public SpecialMediaDraft Clone()
    {
        var copy = new SpecialMediaDraft { ProMax = ProMax.Clone(), Gustavo = Gustavo.Clone() };
        foreach (var kv in PendingSources) copy.PendingSources[kv.Key] = kv.Value;
        return copy;
    }
}

public sealed class OverlayConfig
{
    public MediaRef Image { get; set; } = new();
    public int SizePct { get; set; } = 100;
    public int OpacityPct { get; set; } = 100;

    public OverlayConfig Clone() => new()
    {
        Image = Image.Clone(),
        SizePct = SizePct,
        OpacityPct = OpacityPct
    };
}

public sealed class ReactionsConfig
{
    public int Version { get; set; } = 1;

    // Explicit `"overlay": null` when there is no overlay.
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public OverlayConfig? Overlay { get; set; }

    // Always written (defaults when absent in old configs): media + volume for
    // PRO MAX and GUSTAVO, editable in the Reaction Manager.
    public ProMaxConfig? ProMax { get; set; }

    public GustavoConfig? Gustavo { get; set; }

    public List<ReactionDef> Reactions { get; set; } = new();
}

/// <summary>A reaction being edited in memory, with optional pending asset sources to copy on save.</summary>
public sealed class ReactionDraft
{
    public ReactionDef Def { get; set; } = new();
    public bool IsNew { get; set; }
    // New MP3 picked in the dialog (media pending sources live on MediaItem.PendingSource).
    public string? NewAudioSource { get; set; }
}

/// <summary>Represents a source file waiting to be copied into extension-host/assets/reactions/.</summary>
public sealed record PendingCopy(string SourceFullPath, string DestinationFullPath);

public static class Drafts
{
    public static ReactionDraft Clone(ReactionDraft d) => new()
    {
        Def = d.Def.Clone(),
        IsNew = d.IsNew,
        NewAudioSource = d.NewAudioSource
    };
}

public sealed class SizeChoice
{
    public int Pct { get; init; }
    public string Text { get; init; } = "";
    public override string ToString() => Text;

    public static SizeChoice[] ForOverlay { get; } =
    {
        new() { Pct = 100, Text = "100%" },
        new() { Pct = 75, Text = "75%" },
        new() { Pct = 50, Text = "50%" },
        new() { Pct = 25, Text = "25%" }
    };
}
