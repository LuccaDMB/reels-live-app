using System.Text.Json.Serialization;

namespace ReactionManager;

public sealed class MediaRef
{
    public string Path { get; set; } = "";
    public string Mime { get; set; } = "";

    public MediaRef Clone() => new() { Path = Path, Mime = Mime };
}

public sealed class ReactionDef
{
    private int _visualDurationMs = ReactionTypes.DefaultVisualDurationMs;
    private int _audioDurationMs = ReactionTypes.DefaultAudioDurationMs;

    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public int SizePct { get; set; } = 100;

    // How long the image/GIF/video stays on screen (overlay included), default 5 s.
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

    // Video sound choice: true = muted video (loops silently), false = video
    // plays its own sound. Null on image/GIF reactions (no video); legacy
    // configs without this field default to muted when they have an MP3.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? VideoMuted { get; set; }

    // MP3 playback volume, 0-100 (default 100 = full volume).
    public int Mp3VolumePct { get; set; } = ReactionTypes.DefaultMp3VolumePct;

    // Legacy pre-split fields (read from old reactions.json, migrated by
    // ConfigStore.Normalize and never written to new configs).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DurationMs { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ImageFadeMs { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Video { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MediaRef? Audio { get; set; }

    public ReactionDef Clone() => new()
    {
        Id = Id,
        Label = Label,
        SizePct = SizePct,
        VisualDurationMs = VisualDurationMs,
        AudioDurationMs = AudioDurationMs,
        TransparencyPct = TransparencyPct,
        VideoMuted = VideoMuted,
        Mp3VolumePct = Mp3VolumePct,
        DurationMs = DurationMs,
        ImageFadeMs = ImageFadeMs,
        Image = Image?.Clone(),
        Video = Video?.Clone(),
        Audio = Audio?.Clone()
    };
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

    public List<ReactionDef> Reactions { get; set; } = new();
}

/// <summary>A reaction being edited in memory, with optional pending asset sources to copy on save.</summary>
public sealed class ReactionDraft
{
    public ReactionDef Def { get; set; } = new();
    public bool IsNew { get; set; }
    public string? NewImageSource { get; set; }
    public string? NewVideoSource { get; set; }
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
        NewImageSource = d.NewImageSource,
        NewVideoSource = d.NewVideoSource,
        NewAudioSource = d.NewAudioSource
    };
}

public sealed class SizeChoice
{
    public int Pct { get; init; }
    public string Text { get; init; } = "";
    public override string ToString() => Text;

    public static SizeChoice[] ForReaction { get; } =
    {
        new() { Pct = 100, Text = "100% (tela cheia)" },
        new() { Pct = 75, Text = "75%" },
        new() { Pct = 50, Text = "50%" },
        new() { Pct = 25, Text = "25%" }
    };

    public static SizeChoice[] ForOverlay { get; } =
    {
        new() { Pct = 100, Text = "100%" },
        new() { Pct = 75, Text = "75%" },
        new() { Pct = 50, Text = "50%" },
        new() { Pct = 25, Text = "25%" }
    };
}
