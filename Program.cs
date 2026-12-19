using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ReelsLiveApp;
using ReelsLiveApp.Models;
using ReelsLiveApp.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LiveAppOptions>(builder.Configuration.GetSection("LiveApp"));
builder.Services.AddHttpClient("Tenor", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
    client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,image/gif,image/webp,*/*");
});

builder.Services.AddSingleton<LiveStateService>();
builder.Services.AddSingleton<TenorGifService>();
builder.Services.AddSingleton<WindowsPauseLauncher>();
builder.Services.AddHostedService<LiveBackgroundTicker>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("ExtensionAndLocal", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

app.UseCors("ExtensionAndLocal");
app.UseStaticFiles();

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
};

bool IsHostAllowed(HttpContext ctx)
{
    var opts = ctx.RequestServices.GetRequiredService<IOptions<LiveAppOptions>>().Value;
    if (opts.AllowRemoteHostAccess) return true;

    var remote = ctx.Connection.RemoteIpAddress;
    if (remote is null) return true;
    if (IPAddress.IsLoopback(remote)) return true;
    if (remote.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(remote.MapToIPv4())) return true;
    return false;
}

IResult ForbiddenHost() => Results.Json(
    new { error = "Acesso restrito ao PC do host (localhost)." },
    statusCode: StatusCodes.Status403Forbidden);

// Page routes
app.MapGet("/", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.WebRootPath, "index.html"), "text/html; charset=utf-8"));

app.MapGet("/host", (HttpContext ctx, IWebHostEnvironment env) =>
    IsHostAllowed(ctx)
        ? Results.File(Path.Combine(env.WebRootPath, "host.html"), "text/html; charset=utf-8")
        : ForbiddenHost());

app.MapGet("/overlay", (HttpContext ctx, IWebHostEnvironment env) =>
    IsHostAllowed(ctx)
        ? Results.File(Path.Combine(env.WebRootPath, "overlay.html"), "text/html; charset=utf-8")
        : ForbiddenHost());

// Tenor GIF proxy/cache endpoint (downloads exact GIF from user's Tenor links)
app.MapGet("/api/tenor-gif/{key}", async (string key, TenorGifService tenor, CancellationToken ct) =>
{
    var (bytes, contentType, _) = await tenor.GetGifAsync(key, ct);
    if (bytes is null)
        return Results.NotFound(new { error = "GIF não pôde ser baixado do Tenor agora." });

    return Results.File(bytes, contentType, enableRangeProcessing: false);
});

// ========================
// PUBLIC VIEWER ENDPOINTS
// ========================
app.MapGet("/api/state", (string? viewerId, LiveStateService state) =>
    Results.Ok(state.GetPublicState(viewerId)));

app.MapPost("/api/heartbeat", (HeartbeatRequest req, LiveStateService state) =>
{
    state.RegisterHeartbeat(req.ViewerId, req.Name);
    return Results.Ok(state.GetPublicState(req.ViewerId));
});

app.MapPost("/api/leave", (HeartbeatRequest req, LiveStateService state) =>
{
    state.RemoveViewer(req.ViewerId);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/skip-vote", (SkipVoteRequest req, LiveStateService state) =>
{
    if (string.IsNullOrWhiteSpace(req.ViewerId))
        return Results.BadRequest(new { error = "viewerId obrigatório." });

    var result = state.ToggleSkipVote(req.ViewerId, req.Name, req.Vote);
    return Results.Ok(new
    {
        voted = result.Voted,
        votes = result.Votes,
        threshold = result.Threshold,
        skipped = result.Skipped,
        state = state.GetPublicState(req.ViewerId)
    });
});

app.MapPost("/api/pro-max", (ProMaxRequest req, LiveStateService state) =>
{
    var (ok, error, cooldownRemaining) = state.TriggerProMax(req.ViewerId, req.Name);
    if (!ok)
        return Results.Json(new { ok = false, error, cooldownRemaining }, statusCode: StatusCodes.Status429TooManyRequests);

    return Results.Ok(new { ok = true, state = state.GetPublicState(req.ViewerId) });
});

app.MapPost("/api/pause-request", (CreatePauseRequestDto req, LiveStateService state) =>
{
    try
    {
        var created = state.SubmitPauseRequest(req);
        return Results.Ok(new
        {
            ok = true,
            request = new
            {
                created.Id,
                created.DurationSeconds,
                created.Status,
                created.CreatedAt
            },
            message = "Solicitação enviada apenas para o host!"
        });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { ok = false, error = ex.Message });
    }
});

// Viewer SSE stream (NEVER exposes pause justifications!)
app.MapGet("/api/events/viewer", async (HttpContext ctx, string? viewerId, LiveStateService state, CancellationToken ct) =>
{
    ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.Connection = "keep-alive";

    var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signalLock = new object();
    var dirty = true;

    void OnChanged()
    {
        lock (signalLock)
        {
            dirty = true;
            tcs.TrySetResult();
        }
    }

    state.StateChanged += OnChanged;
    try
    {
        while (!ct.IsCancellationRequested)
        {
            bool shouldSend;
            lock (signalLock)
            {
                shouldSend = dirty;
                dirty = false;
                if (tcs.Task.IsCompleted) tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (shouldSend)
            {
                var payload = JsonSerializer.Serialize(state.GetPublicState(viewerId), jsonOptions);
                await ctx.Response.WriteAsync($"data: {payload}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }

            await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(15), ct));
            if (!dirty)
            {
                await ctx.Response.WriteAsync(": ping\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        state.StateChanged -= OnChanged;
    }
});

// ========================
// HOST & EXTENSION ENDPOINTS (LOCALHOST ONLY)
// ========================
app.MapGet("/api/host/state", (HttpContext ctx, LiveStateService state) =>
    IsHostAllowed(ctx) ? Results.Ok(state.GetHostState()) : ForbiddenHost());

app.MapGet("/api/overlay/state", (HttpContext ctx, LiveStateService state) =>
    IsHostAllowed(ctx) ? Results.Ok(state.GetOverlayState()) : ForbiddenHost());

app.MapPost("/api/host/reel", (HttpContext ctx, ReelUpdateDto dto, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    try
    {
        var reel = state.UpdateReel(dto, dto.Source ?? "extension");
        return Results.Ok(new { ok = true, reel });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { ok = false, error = ex.Message });
    }
});

app.MapPost("/api/host/extension-ping", (HttpContext ctx, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    state.TouchExtension();
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/host/skip", (HttpContext ctx, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    var ev = state.ForceSkip("HOST");
    return Results.Ok(new { ok = true, skipEvent = ev });
});

app.MapPost("/api/host/pro-max", (HttpContext ctx, ProMaxRequest? req, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    state.TriggerProMax("host", string.IsNullOrWhiteSpace(req?.Name) ? "HOST" : req.Name, bypassCooldown: true);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/host/pro-max/stop", (HttpContext ctx, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    state.StopProMax();
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/host/pause-requests/{id}/decide", (
    HttpContext ctx,
    string id,
    PauseDecisionDto dto,
    LiveStateService state,
    WindowsPauseLauncher launcher) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    var res = state.DecidePauseRequest(id, dto);
    if (res.Request is null) return Results.NotFound(new { error = "Solicitação não encontrada." });

    bool launchedWindows = false;
    if (res.StartPause && (res.Mode is "windows" or "both"))
    {
        launchedWindows = launcher.TryLaunchPauseWindows();
    }

    return Results.Ok(new { ok = true, request = res.Request, launchedWindows });
});

app.MapPost("/api/host/pause/start", (
    HttpContext ctx,
    ManualPauseDto dto,
    LiveStateService state,
    WindowsPauseLauncher launcher) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    var (pauseState, mode) = state.StartManualPause(dto);
    bool launchedWindows = false;
    if (mode is "windows" or "both")
    {
        launchedWindows = launcher.TryLaunchPauseWindows();
    }
    return Results.Ok(new { ok = true, pause = pauseState, launchedWindows });
});

app.MapPost("/api/host/pause/extend", (HttpContext ctx, int? seconds, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    state.ExtendPause(seconds ?? 30);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/host/pause/stop", (HttpContext ctx, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    state.EndPause();
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/host/settings", (HttpContext ctx, SettingsUpdateDto dto, LiveStateService state) =>
{
    if (!IsHostAllowed(ctx)) return ForbiddenHost();
    var updated = state.UpdateSettings(dto);
    return Results.Ok(new { ok = true, settings = updated });
});

// Host SSE stream (includes private pause requests + justifications)
app.MapGet("/api/events/host", async (HttpContext ctx, LiveStateService state, CancellationToken ct) =>
{
    if (!IsHostAllowed(ctx))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.Connection = "keep-alive";

    var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signalLock = new object();
    var dirty = true;

    void OnChanged()
    {
        lock (signalLock)
        {
            dirty = true;
            tcs.TrySetResult();
        }
    }

    state.StateChanged += OnChanged;
    try
    {
        while (!ct.IsCancellationRequested)
        {
            bool shouldSend;
            lock (signalLock)
            {
                shouldSend = dirty;
                dirty = false;
                if (tcs.Task.IsCompleted) tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (shouldSend)
            {
                var payload = JsonSerializer.Serialize(state.GetHostState(), jsonOptions);
                await ctx.Response.WriteAsync($"data: {payload}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }

            await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(15), ct));
            if (!dirty)
            {
                await ctx.Response.WriteAsync(": ping\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        state.StateChanged -= OnChanged;
    }
});

// Overlay SSE stream
app.MapGet("/api/events/overlay", async (HttpContext ctx, LiveStateService state, CancellationToken ct) =>
{
    if (!IsHostAllowed(ctx))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.Connection = "keep-alive";

    var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signalLock = new object();
    var dirty = true;

    void OnChanged()
    {
        lock (signalLock)
        {
            dirty = true;
            tcs.TrySetResult();
        }
    }

    state.StateChanged += OnChanged;
    try
    {
        while (!ct.IsCancellationRequested)
        {
            bool shouldSend;
            lock (signalLock)
            {
                shouldSend = dirty;
                dirty = false;
                if (tcs.Task.IsCompleted) tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (shouldSend)
            {
                var payload = JsonSerializer.Serialize(state.GetOverlayState(), jsonOptions);
                await ctx.Response.WriteAsync($"data: {payload}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }

            await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(15), ct));
            if (!dirty)
            {
                await ctx.Response.WriteAsync(": ping\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        state.StateChanged -= OnChanged;
    }
});

// Extension SSE stream (delivers SKIP commands to the host's Instagram tab)
app.MapGet("/api/events/extension", async (HttpContext ctx, LiveStateService state, CancellationToken ct) =>
{
    if (!IsHostAllowed(ctx))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.Connection = "keep-alive";

    state.TouchExtension();
    var queue = new System.Collections.Concurrent.ConcurrentQueue<SkipTriggerEvent>();
    var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    void OnSkip(SkipTriggerEvent ev)
    {
        queue.Enqueue(ev);
        tcs.TrySetResult();
    }

    state.SkipTriggered += OnSkip;
    try
    {
        await ctx.Response.WriteAsync("event: connected\ndata: {\"ok\":true}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        while (!ct.IsCancellationRequested)
        {
            while (queue.TryDequeue(out var ev))
            {
                var payload = JsonSerializer.Serialize(ev, jsonOptions);
                await ctx.Response.WriteAsync($"event: skip\ndata: {payload}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }

            if (tcs.Task.IsCompleted) tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(10), ct));
            state.TouchExtension();

            if (queue.IsEmpty)
            {
                await ctx.Response.WriteAsync(": ping\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        state.SkipTriggered -= OnSkip;
    }
});

app.Run();
