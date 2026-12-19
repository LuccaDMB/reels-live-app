using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ReelsLiveApp.Models;

namespace ReelsLiveApp.Services;

public sealed class LiveStateService
{
    private readonly object _lock = new();
    private readonly LiveAppOptions _options;
    private readonly LiveSettings _settings;
    private readonly ILogger<LiveStateService> _logger;

    private readonly Dictionary<string, ViewerSession> _viewers = new();
    private readonly HashSet<string> _skipVotes = new();
    private readonly List<PauseRequest> _pauseRequests = [];
    private readonly List<EventLogItem> _logs = [];

    private ReelInfo? _currentReel;
    private DateTimeOffset? _extensionLastSeen;
    private DateTimeOffset? _lastProMaxAt;
    private DateTimeOffset? _lastSkipAt;
    private long _proMaxSequence;
    private long _skipSequence;

    private ProMaxState _proMax = new(false, null, null, string.Empty, 0);
    private PauseState _pause = new(false, null, null, 0, "overlay", null, null, null);
    private SkipTriggerEvent? _lastSkipEvent;

    public event Action? StateChanged;
    public event Action<SkipTriggerEvent>? SkipTriggered;

    private static readonly Regex ReelUrlRegex = new(
        @"instagram\.com/(?:[A-Za-z0-9._-]+/)?reels?/([A-Za-z0-9_-]{5,30})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public LiveStateService(IOptions<LiveAppOptions> options, ILogger<LiveStateService> logger)
    {
        _options = options.Value;
        _logger = logger;
        _settings = new LiveSettings
        {
            ProMaxCooldownSeconds = Math.Clamp(_options.ProMaxCooldownSeconds, 0, 120),
            ProMaxDurationSeconds = Math.Clamp(_options.ProMaxDurationSeconds, 3, 60),
            SkipCooldownSeconds = Math.Clamp(_options.SkipCooldownSeconds, 0, 60),
            ShowPauseCountdownOnOverlay = true,
            ShowPauseReasonOnOverlay = false,
            OverlayShowHudWhenIdle = false,
            AutoLaunchWindowsPause = false
        };

        AddLogUnsafe("system", "Servidor iniciado. Aguardando conexão da extensão do Instagram e espectadores.");
    }

    public LiveAppOptions Options => _options;

    public void TouchExtension()
    {
        bool changed = false;
        lock (_lock)
        {
            bool wasConnected = IsExtensionConnectedUnsafe();
            _extensionLastSeen = DateTimeOffset.UtcNow;
            if (!wasConnected)
            {
                changed = true;
                AddLogUnsafe("extension", "Extensão do navegador conectada!");
            }
        }
        if (changed) RaiseStateChanged();
    }

    public ReelInfo UpdateReel(ReelUpdateDto dto, string defaultSource = "extension")
    {
        var rawUrl = (dto.Url ?? string.Empty).Trim();
        var code = (dto.Code ?? string.Empty).Trim();
        var match = ReelUrlRegex.Match(rawUrl);

        if (string.IsNullOrEmpty(code) && match.Success)
        {
            code = match.Groups[1].Value;
        }
        if (string.IsNullOrEmpty(code) && Regex.IsMatch(rawUrl, @"^[A-Za-z0-9_-]{5,30}$"))
        {
            code = rawUrl;
            rawUrl = $"https://www.instagram.com/reel/{code}/";
        }
        if (string.IsNullOrEmpty(code))
        {
            throw new ArgumentException("Não foi possível identificar o código do Reel pelo link informado.");
        }

        var normalizedUrl = match.Success
            ? $"https://www.instagram.com/reel/{code}/"
            : (rawUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? rawUrl
                : $"https://www.instagram.com/reel/{code}/");

        var author = string.IsNullOrWhiteSpace(dto.Author) ? string.Empty : dto.Author.Trim().TrimStart('@');
        var caption = string.IsNullOrWhiteSpace(dto.Caption) ? string.Empty : dto.Caption.Trim();
        if (caption.Length > 180) caption = caption[..180] + "…";

        var source = string.IsNullOrWhiteSpace(dto.Source) ? defaultSource : dto.Source.Trim();

        ReelInfo info;
        bool reelChanged;
        lock (_lock)
        {
            if (source == "extension") _extensionLastSeen = DateTimeOffset.UtcNow;
            reelChanged = _currentReel?.Code != code;
            info = new ReelInfo(
                code,
                normalizedUrl,
                string.IsNullOrEmpty(author) ? (_currentReel?.Code == code ? _currentReel.Author : string.Empty) : author,
                string.IsNullOrEmpty(caption) ? (_currentReel?.Code == code ? _currentReel.Caption : string.Empty) : caption,
                reelChanged ? DateTimeOffset.UtcNow : (_currentReel?.DetectedAt ?? DateTimeOffset.UtcNow),
                source
            );

            bool metadataChanged = _currentReel?.Author != info.Author || _currentReel?.Caption != info.Caption || _currentReel?.Source != info.Source;
            _currentReel = info;

            if (reelChanged)
            {
                _skipVotes.Clear();
                AddLogUnsafe("reel", $"Novo Reel detectado: {info.Code}" + (string.IsNullOrEmpty(info.Author) ? "" : $" (@{info.Author})"));
            }
            else if (!metadataChanged)
            {
                return info;
            }
        }

        RaiseStateChanged();
        return info;
    }

    public void RegisterHeartbeat(string viewerId, string? name)
    {
        if (string.IsNullOrWhiteSpace(viewerId)) return;
        var cleanId = SanitizeId(viewerId);
        var cleanName = CleanName(name, cleanId);
        bool changed = false;

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            if (!_viewers.TryGetValue(cleanId, out var existing))
            {
                _viewers[cleanId] = new ViewerSession(cleanId, cleanName, now);
                changed = true;
            }
            else
            {
                _viewers[cleanId] = existing with { Name = cleanName, LastSeen = now };
                if (existing.Name != cleanName) changed = true;
            }
        }

        if (changed) RaiseStateChanged();
    }

    public void RemoveViewer(string viewerId)
    {
        if (string.IsNullOrWhiteSpace(viewerId)) return;
        var cleanId = SanitizeId(viewerId);
        SkipTriggerEvent? skipEvent = null;
        bool changed = false;

        lock (_lock)
        {
            if (_viewers.Remove(cleanId))
            {
                _skipVotes.Remove(cleanId);
                changed = true;
                skipEvent = TryEvaluateSkipUnsafe("Saída de espectador");
            }
        }

        if (changed) RaiseStateChanged();
        if (skipEvent is not null) SkipTriggered?.Invoke(skipEvent);
    }

    public (bool Voted, int Votes, int Threshold, bool Skipped) ToggleSkipVote(string viewerId, string? name, bool? desiredVote)
    {
        var cleanId = SanitizeId(viewerId);
        var cleanName = CleanName(name, cleanId);
        SkipTriggerEvent? skipEvent = null;
        bool voted;
        int votes;
        int threshold;

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            _viewers[cleanId] = new ViewerSession(cleanId, cleanName, now);

            bool shouldVote = desiredVote ?? !_skipVotes.Contains(cleanId);
            if (shouldVote) _skipVotes.Add(cleanId);
            else _skipVotes.Remove(cleanId);

            voted = _skipVotes.Contains(cleanId);
            threshold = GetSkipThresholdUnsafe();
            skipEvent = TryEvaluateSkipUnsafe(cleanName);
            votes = _skipVotes.Count;
        }

        RaiseStateChanged();
        if (skipEvent is not null)
        {
            SkipTriggered?.Invoke(skipEvent);
            return (false, 0, threshold, true);
        }

        return (voted, votes, threshold, false);
    }

    public SkipTriggerEvent ForceSkip(string triggeredBy = "HOST")
    {
        SkipTriggerEvent ev;
        lock (_lock)
        {
            ev = CreateAndCommitSkipUnsafe(triggeredBy, _skipVotes.Count, GetSkipThresholdUnsafe(), _viewers.Count);
        }
        RaiseStateChanged();
        SkipTriggered?.Invoke(ev);
        return ev;
    }

    public (bool Ok, string? Error, int CooldownRemaining) TriggerProMax(string? viewerId, string? name, bool bypassCooldown = false)
    {
        var cleanName = string.IsNullOrWhiteSpace(name) ? "Espectador" : name.Trim();
        if (cleanName.Length > 32) cleanName = cleanName[..32];

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(viewerId))
            {
                var cleanId = SanitizeId(viewerId);
                _viewers[cleanId] = new ViewerSession(cleanId, cleanName, now);
            }

            if (!bypassCooldown && _lastProMaxAt.HasValue)
            {
                var elapsed = (now - _lastProMaxAt.Value).TotalSeconds;
                var remaining = (int)Math.Ceiling(_settings.ProMaxCooldownSeconds - elapsed);
                if (remaining > 0)
                {
                    return (false, $"PRO MAX em recarga. Aguarde {remaining}s.", remaining);
                }
            }

            _proMaxSequence++;
            _lastProMaxAt = now;
            var endsAt = now.AddSeconds(_settings.ProMaxDurationSeconds);
            _proMax = new ProMaxState(true, now, endsAt, cleanName, _proMaxSequence);
            AddLogUnsafe("promax", $"🚨 PRO MAX acionado por {cleanName}! Sirene atômica + GIFs na tela.");
        }

        RaiseStateChanged();
        return (true, null, 0);
    }

    public void StopProMax()
    {
        lock (_lock)
        {
            if (!_proMax.Active) return;
            _proMax = _proMax with { Active = false, EndsAt = DateTimeOffset.UtcNow };
            AddLogUnsafe("promax", "Alerta PRO MAX encerrado pelo host.");
        }
        RaiseStateChanged();
    }

    public PauseRequest SubmitPauseRequest(CreatePauseRequestDto dto)
    {
        var cleanId = SanitizeId(dto.ViewerId);
        var cleanName = CleanName(dto.Name, cleanId);
        var reason = (dto.Reason ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(reason))
            throw new ArgumentException("Informe a razão/justificativa para a pausa.");
        if (reason.Length > 280) reason = reason[..280];

        int duration = Math.Clamp(dto.DurationSeconds, 10, 3600);

        PauseRequest req;
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            _viewers[cleanId] = new ViewerSession(cleanId, cleanName, now);

            // Supersede any old pending request from same viewer so queue stays clean
            for (int i = 0; i < _pauseRequests.Count; i++)
            {
                if (_pauseRequests[i].ViewerId == cleanId && _pauseRequests[i].Status == "pending")
                {
                    _pauseRequests[i] = _pauseRequests[i] with { Status = "cancelled", DecidedAt = now };
                }
            }

            req = new PauseRequest(
                Guid.NewGuid().ToString("N")[..8],
                cleanId,
                cleanName,
                reason,
                duration,
                now,
                "pending",
                null
            );

            _pauseRequests.Insert(0, req);
            if (_pauseRequests.Count > 50) _pauseRequests.RemoveRange(50, _pauseRequests.Count - 50);

            AddLogUnsafe("pause-request", $"Solicitação de pausa de {cleanName} ({FormatDuration(duration)}). Motivo visível apenas para o host.");
        }

        RaiseStateChanged();
        return req;
    }

    public (PauseRequest? Request, bool StartPause, string Mode, int DurationSeconds, string? Reason) DecidePauseRequest(
        string requestId, PauseDecisionDto dto)
    {
        PauseRequest? updated = null;
        string mode = NormalizeMode(dto.Mode);
        int duration = 0;
        string? reason = null;

        lock (_lock)
        {
            var idx = _pauseRequests.FindIndex(r => r.Id == requestId);
            if (idx < 0) return (null, false, mode, 0, null);

            var existing = _pauseRequests[idx];
            var now = DateTimeOffset.UtcNow;

            if (dto.Approve)
            {
                duration = Math.Clamp(dto.OverrideDurationSeconds ?? existing.DurationSeconds, 10, 3600);
                reason = existing.Reason;
                updated = existing with { Status = "approved", DurationSeconds = duration, DecidedAt = now };
                _pauseRequests[idx] = updated;

                _pause = new PauseState(
                    true,
                    now,
                    now.AddSeconds(duration),
                    duration,
                    mode,
                    updated.Id,
                    updated.ViewerName,
                    updated.Reason
                );

                AddLogUnsafe("pause", $"⏸ PAUSA NOS REELS iniciada ({FormatDuration(duration)}) a pedido de {updated.ViewerName}. Modo: {mode}.");
            }
            else
            {
                updated = existing with { Status = "rejected", DecidedAt = now };
                _pauseRequests[idx] = updated;
                AddLogUnsafe("pause-rejected", $"Solicitação de pausa de {updated.ViewerName} recusada pelo host.");
            }
        }

        RaiseStateChanged();
        return (updated, dto.Approve, mode, duration, reason);
    }

    public (PauseState State, string Mode) StartManualPause(ManualPauseDto dto)
    {
        int duration = Math.Clamp(dto.DurationSeconds <= 0 ? 120 : dto.DurationSeconds, 10, 3600);
        string mode = NormalizeMode(dto.Mode);
        PauseState state;

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            state = new PauseState(
                true,
                now,
                now.AddSeconds(duration),
                duration,
                mode,
                null,
                "HOST",
                string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim()
            );
            _pause = state;
            AddLogUnsafe("pause", $"⏸ PAUSA NOS REELS iniciada manualmente pelo host ({FormatDuration(duration)}). Modo: {mode}.");
        }

        RaiseStateChanged();
        return (state, mode);
    }

    public void ExtendPause(int extraSeconds)
    {
        lock (_lock)
        {
            if (!_pause.Active || !_pause.EndsAt.HasValue) return;
            var clamped = Math.Clamp(extraSeconds, 10, 600);
            _pause = _pause with
            {
                EndsAt = _pause.EndsAt.Value.AddSeconds(clamped),
                DurationSeconds = _pause.DurationSeconds + clamped
            };
            AddLogUnsafe("pause", $"Pausa estendida em +{FormatDuration(clamped)}.");
        }
        RaiseStateChanged();
    }

    public void EndPause()
    {
        lock (_lock)
        {
            if (!_pause.Active) return;
            _pause = new PauseState(false, null, null, 0, "overlay", null, null, null);
            AddLogUnsafe("pause", "▶ Pausa encerrada. De volta aos Reels!");
        }
        RaiseStateChanged();
    }

    public LiveSettings UpdateSettings(SettingsUpdateDto dto)
    {
        lock (_lock)
        {
            if (dto.ProMaxCooldownSeconds.HasValue)
                _settings.ProMaxCooldownSeconds = Math.Clamp(dto.ProMaxCooldownSeconds.Value, 0, 120);
            if (dto.ProMaxDurationSeconds.HasValue)
                _settings.ProMaxDurationSeconds = Math.Clamp(dto.ProMaxDurationSeconds.Value, 3, 60);
            if (dto.SkipCooldownSeconds.HasValue)
                _settings.SkipCooldownSeconds = Math.Clamp(dto.SkipCooldownSeconds.Value, 0, 60);
            if (dto.ShowPauseCountdownOnOverlay.HasValue)
                _settings.ShowPauseCountdownOnOverlay = dto.ShowPauseCountdownOnOverlay.Value;
            if (dto.ShowPauseReasonOnOverlay.HasValue)
                _settings.ShowPauseReasonOnOverlay = dto.ShowPauseReasonOnOverlay.Value;
            if (dto.OverlayShowHudWhenIdle.HasValue)
                _settings.OverlayShowHudWhenIdle = dto.OverlayShowHudWhenIdle.Value;
            if (dto.AutoLaunchWindowsPause.HasValue)
                _settings.AutoLaunchWindowsPause = dto.AutoLaunchWindowsPause.Value;
        }
        RaiseStateChanged();
        return _settings;
    }

    public void Tick()
    {
        bool changed = false;
        SkipTriggerEvent? skipEvent = null;

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            var cutoff = now.AddSeconds(-Math.Max(8, _options.ViewerTimeoutSeconds));
            var expiredIds = _viewers.Where(kv => kv.Value.LastSeen < cutoff).Select(kv => kv.Key).ToList();
            if (expiredIds.Count > 0)
            {
                foreach (var id in expiredIds)
                {
                    _viewers.Remove(id);
                    _skipVotes.Remove(id);
                }
                changed = true;
                skipEvent = TryEvaluateSkipUnsafe("Atualização de espectadores");
            }

            if (_proMax.Active && _proMax.EndsAt.HasValue && now >= _proMax.EndsAt.Value)
            {
                _proMax = _proMax with { Active = false };
                changed = true;
            }

            if (_pause.Active && _pause.EndsAt.HasValue && now >= _pause.EndsAt.Value)
            {
                _pause = new PauseState(false, null, null, 0, "overlay", null, null, null);
                AddLogUnsafe("pause", "▶ Tempo de pausa finalizado! De volta aos Reels.");
                changed = true;
            }
        }

        if (changed) RaiseStateChanged();
        if (skipEvent is not null) SkipTriggered?.Invoke(skipEvent);
    }

    public object GetPublicState(string? viewerId = null)
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            int viewerCount = _viewers.Count;
            int threshold = GetSkipThresholdUnsafe();
            int votes = _skipVotes.Count;
            bool myVote = !string.IsNullOrWhiteSpace(viewerId) && _skipVotes.Contains(SanitizeId(viewerId));

            int cooldownRemaining = 0;
            if (_lastProMaxAt.HasValue)
            {
                var remaining = (int)Math.Ceiling(_settings.ProMaxCooldownSeconds - (now - _lastProMaxAt.Value).TotalSeconds);
                if (remaining > 0) cooldownRemaining = remaining;
            }

            object? myLastPause = null;
            if (!string.IsNullOrWhiteSpace(viewerId))
            {
                var cleanId = SanitizeId(viewerId);
                var req = _pauseRequests.FirstOrDefault(r => r.ViewerId == cleanId);
                if (req is not null)
                {
                    myLastPause = new
                    {
                        req.Id,
                        req.DurationSeconds,
                        req.Status,
                        req.CreatedAt,
                        req.DecidedAt
                    };
                }
            }

            return new
            {
                serverTime = now,
                currentReel = _currentReel,
                extensionConnected = IsExtensionConnectedUnsafe(),
                viewerCount,
                skipVotes = votes,
                skipThreshold = threshold,
                mySkipVote = myVote,
                lastSkipEvent = _lastSkipEvent,
                proMax = new
                {
                    _proMax.Active,
                    _proMax.StartedAt,
                    _proMax.EndsAt,
                    _proMax.TriggeredBy,
                    _proMax.Sequence,
                    cooldownRemainingSeconds = cooldownRemaining,
                    cooldownSeconds = _settings.ProMaxCooldownSeconds
                },
                pause = new
                {
                    _pause.Active,
                    _pause.StartedAt,
                    _pause.EndsAt,
                    _pause.DurationSeconds
                    // NOTE: Justification/Reason is intentionally excluded from public state!
                },
                myPauseRequest = myLastPause,
                pauseVideoUrl = _options.PauseVideoUrl,
                pauseText = _options.PauseText
            };
        }
    }

    public object GetHostState()
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            var threshold = GetSkipThresholdUnsafe();
            var voters = _skipVotes
                .Select(id => _viewers.TryGetValue(id, out var v) ? v.Name : id)
                .ToList();

            int cooldownRemaining = 0;
            if (_lastProMaxAt.HasValue)
            {
                var remaining = (int)Math.Ceiling(_settings.ProMaxCooldownSeconds - (now - _lastProMaxAt.Value).TotalSeconds);
                if (remaining > 0) cooldownRemaining = remaining;
            }

            return new
            {
                serverTime = now,
                currentReel = _currentReel,
                extensionConnected = IsExtensionConnectedUnsafe(),
                extensionLastSeen = _extensionLastSeen,
                viewerCount = _viewers.Count,
                viewers = _viewers.Values.OrderByDescending(v => v.LastSeen).ToList(),
                skipVotes = _skipVotes.Count,
                skipThreshold = threshold,
                skipVoters = voters,
                lastSkipEvent = _lastSkipEvent,
                proMax = new
                {
                    _proMax.Active,
                    _proMax.StartedAt,
                    _proMax.EndsAt,
                    _proMax.TriggeredBy,
                    _proMax.Sequence,
                    cooldownRemainingSeconds = cooldownRemaining
                },
                pause = _pause,
                pendingPauseRequests = _pauseRequests.Where(r => r.Status == "pending").ToList(),
                recentPauseRequests = _pauseRequests.Take(20).ToList(),
                logs = _logs.Take(40).ToList(),
                settings = _settings,
                pauseVideoId = _options.PauseVideoId,
                pauseVideoUrl = _options.PauseVideoUrl,
                pauseText = _options.PauseText,
                tenorGifs = _options.TenorGifs.Select(g => new
                {
                    g.Key,
                    g.Title,
                    g.PageUrl,
                    proxyUrl = $"/api/tenor-gif/{g.Key}"
                }).ToList(),
                lanUrls = GetLanUrls()
            };
        }
    }

    public object GetOverlayState()
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            return new
            {
                serverTime = now,
                currentReel = _currentReel,
                viewerCount = _viewers.Count,
                skipVotes = _skipVotes.Count,
                skipThreshold = GetSkipThresholdUnsafe(),
                lastSkipEvent = _lastSkipEvent,
                proMax = _proMax,
                pause = new
                {
                    _pause.Active,
                    _pause.StartedAt,
                    _pause.EndsAt,
                    _pause.DurationSeconds,
                    _pause.Mode,
                    _pause.RequestedBy,
                    reason = _settings.ShowPauseReasonOnOverlay ? _pause.Reason : null
                },
                settings = new
                {
                    _settings.ShowPauseCountdownOnOverlay,
                    _settings.ShowPauseReasonOnOverlay,
                    _settings.OverlayShowHudWhenIdle,
                    _settings.ProMaxDurationSeconds
                },
                pauseVideoId = _options.PauseVideoId,
                pauseVideoUrl = _options.PauseVideoUrl,
                pauseText = _options.PauseText,
                tenorGifs = _options.TenorGifs.Select(g => new
                {
                    g.Key,
                    g.Title,
                    g.PageUrl,
                    proxyUrl = $"/api/tenor-gif/{g.Key}"
                }).ToList()
            };
        }
    }

    private SkipTriggerEvent? TryEvaluateSkipUnsafe(string lastVoterName)
    {
        int viewerCount = _viewers.Count;
        if (viewerCount == 0 || _skipVotes.Count == 0) return null;

        int threshold = GetSkipThresholdUnsafe();
        if (_skipVotes.Count < threshold) return null;

        var now = DateTimeOffset.UtcNow;
        if (_lastSkipAt.HasValue && (now - _lastSkipAt.Value).TotalSeconds < _settings.SkipCooldownSeconds)
        {
            return null;
        }

        return CreateAndCommitSkipUnsafe(lastVoterName, _skipVotes.Count, threshold, viewerCount);
    }

    private SkipTriggerEvent CreateAndCommitSkipUnsafe(string triggeredBy, int votes, int threshold, int viewerCount)
    {
        var now = DateTimeOffset.UtcNow;
        _skipSequence++;
        _lastSkipAt = now;
        _skipVotes.Clear();

        var ev = new SkipTriggerEvent(
            _skipSequence,
            _currentReel?.Code ?? "desconhecido",
            _currentReel?.Url ?? string.Empty,
            votes,
            threshold,
            viewerCount,
            now,
            triggeredBy
        );

        _lastSkipEvent = ev;
        AddLogUnsafe("skip", $"⏭ SKIP disparado! ({votes}/{threshold} votos, por {triggeredBy})");
        return ev;
    }

    private int GetSkipThresholdUnsafe()
    {
        if (_viewers.Count <= 1) return 1;
        return (int)Math.Ceiling(_viewers.Count / 2.0);
    }

    private bool IsExtensionConnectedUnsafe()
    {
        return _extensionLastSeen.HasValue && (DateTimeOffset.UtcNow - _extensionLastSeen.Value).TotalSeconds < 20;
    }

    private void AddLogUnsafe(string type, string message)
    {
        _logs.Insert(0, new EventLogItem(Guid.NewGuid().ToString("N")[..8], type, message, DateTimeOffset.UtcNow));
        if (_logs.Count > 100) _logs.RemoveRange(100, _logs.Count - 100);
    }

    private void RaiseStateChanged()
    {
        try
        {
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error notifying state listeners");
        }
    }

    private static string SanitizeId(string raw)
    {
        var clean = Regex.Replace(raw.Trim(), @"[^A-Za-z0-9_-]", "");
        if (clean.Length > 40) clean = clean[..40];
        return string.IsNullOrEmpty(clean) ? Guid.NewGuid().ToString("N")[..12] : clean;
    }

    private static string CleanName(string? name, string fallbackId)
    {
        var clean = (name ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
            return $"Viewer-{fallbackId[..Math.Min(4, fallbackId.Length)].ToUpperInvariant()}";
        return clean.Length > 28 ? clean[..28] : clean;
    }

    private static string NormalizeMode(string? mode) => (mode ?? "overlay").ToLowerInvariant() switch
    {
        "windows" => "windows",
        "both" => "both",
        _ => "overlay"
    };

    private static string FormatDuration(int seconds)
    {
        if (seconds < 60) return $"{seconds}s";
        var min = seconds / 60;
        var rem = seconds % 60;
        return rem == 0 ? $"{min} min" : $"{min}m {rem}s";
    }

    private static List<string> GetLanUrls()
    {
        var urls = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                    {
                        urls.Add($"http://{ua.Address}:5150/");
                    }
                }
            }
        }
        catch
        {
            // Ignore interface enumeration issues
        }
        return urls.Distinct().ToList();
    }
}
