namespace ReelsLiveApp.Models;

public record TenorGifConfig
{
    public string Key { get; init; } = string.Empty;
    public string PageUrl { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
}

public record LiveAppOptions
{
    public int ProMaxCooldownSeconds { get; init; } = 8;
    public int ProMaxDurationSeconds { get; init; } = 10;
    public int ViewerTimeoutSeconds { get; init; } = 18;
    public int SkipCooldownSeconds { get; init; } = 3;
    public string PauseVideoId { get; init; } = "q1X43lcU7Ck";
    public string PauseVideoUrl { get; init; } = "https://www.youtube.com/watch?v=q1X43lcU7Ck";
    public string PauseText { get; init; } = "PAUSA NOS REELS!!!";
    public bool AllowRemoteHostAccess { get; init; } = false;
    public List<TenorGifConfig> TenorGifs { get; init; } = [];
}

public record ReelInfo(
    string Code,
    string Url,
    string Author,
    string Caption,
    DateTimeOffset DetectedAt,
    string Source
);

public record ViewerSession(
    string Id,
    string Name,
    DateTimeOffset LastSeen
);

public record PauseRequest(
    string Id,
    string ViewerId,
    string ViewerName,
    string Reason,
    int DurationSeconds,
    DateTimeOffset CreatedAt,
    string Status,
    DateTimeOffset? DecidedAt
);

public record EventLogItem(
    string Id,
    string Type,
    string Message,
    DateTimeOffset Timestamp
);

public record ProMaxState(
    bool Active,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndsAt,
    string TriggeredBy,
    long Sequence
);

public record PauseState(
    bool Active,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndsAt,
    int DurationSeconds,
    string Mode,
    string? ApprovedRequestId,
    string? RequestedBy,
    string? Reason
);

public class LiveSettings
{
    public int ProMaxCooldownSeconds { get; set; } = 8;
    public int ProMaxDurationSeconds { get; set; } = 10;
    public int SkipCooldownSeconds { get; set; } = 3;
    public bool ShowPauseCountdownOnOverlay { get; set; } = true;
    public bool ShowPauseReasonOnOverlay { get; set; } = false;
    public bool OverlayShowHudWhenIdle { get; set; } = false;
    public bool AutoLaunchWindowsPause { get; set; } = false;
}

public record SkipTriggerEvent(
    long Sequence,
    string ReelCode,
    string ReelUrl,
    int Votes,
    int Threshold,
    int ViewerCount,
    DateTimeOffset TriggeredAt,
    string TriggeredBy
);

// Request DTOs
public record HeartbeatRequest(string ViewerId, string? Name);
public record SkipVoteRequest(string ViewerId, string? Name, bool? Vote);
public record ProMaxRequest(string? ViewerId, string? Name);
public record CreatePauseRequestDto(string ViewerId, string? Name, string Reason, int DurationSeconds);
public record ReelUpdateDto(string Url, string? Code, string? Author, string? Caption, string? Source);
public record PauseDecisionDto(bool Approve, string? Mode, int? OverrideDurationSeconds);
public record ManualPauseDto(int DurationSeconds, string? Mode, string? Reason);
public record SettingsUpdateDto(
    int? ProMaxCooldownSeconds,
    int? ProMaxDurationSeconds,
    int? SkipCooldownSeconds,
    bool? ShowPauseCountdownOnOverlay,
    bool? ShowPauseReasonOnOverlay,
    bool? OverlayShowHudWhenIdle,
    bool? AutoLaunchWindowsPause
);
