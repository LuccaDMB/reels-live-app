using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReactionManager;

/// <summary>One positioned visual of a reaction in the browser preview window.</summary>
public sealed class PreviewMediaItem
{
    public string Path { get; set; } = "";
    public bool IsVideo { get; set; }
    // Box center and size, in % of the viewport (same convention as MediaItem).
    public double XPct { get; set; } = MediaGeometry.DefaultXPct;
    public double YPct { get; set; } = MediaGeometry.DefaultYPct;
    public double WPct { get; set; } = MediaGeometry.DefaultWPct;
    public double HPct { get; set; } = MediaGeometry.DefaultHPct;
    // Video only: true = muted (loops silently), false = plays its own sound.
    public bool Muted { get; set; }
    // Video only: own volume 0-100.
    public int VolumePct { get; set; } = ReactionTypes.DefaultVideoVolumePct;
    // Per-media transparency (0-90); null = inherit the reaction-level value.
    public int? TransparencyPct { get; set; }
}

/// <summary>Everything needed to replay one reaction in the browser preview window.</summary>
public sealed class PreviewSpec
{
    public string Label { get; set; } = "";
    public List<PreviewMediaItem> Items { get; set; } = new();
    public string? AudioPath { get; set; }
    public int VisualDurationMs { get; set; } = ReactionTypes.DefaultVisualDurationMs;
    public int AudioDurationMs { get; set; } = ReactionTypes.DefaultAudioDurationMs;
    public int TransparencyPct { get; set; } = ReactionTypes.DefaultTransparencyPct;
    // MP3 volume 0-100 (100 = full volume).
    public int Mp3VolumePct { get; set; } = ReactionTypes.DefaultMp3VolumePct;
    public string? OverlayPath { get; set; }
    public int OverlaySizePct { get; set; } = 100;
    public int OverlayOpacityPct { get; set; } = 100;

    public static bool IsVideoItem(PreviewMediaItem item) => item.IsVideo || ReactionTypes.IsVideoFile(item.Path);

    public List<PreviewMediaItem> ValidItems =>
        (Items ?? new List<PreviewMediaItem>())
            .Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Path))
            .ToList();

    public bool HasVisual => ValidItems.Count > 0;
    public bool HasVideo => ValidItems.Any(IsVideoItem);
    public bool HasAudio => !string.IsNullOrWhiteSpace(AudioPath);
    public bool HasOverlay => !string.IsNullOrWhiteSpace(OverlayPath);

    public int EffectiveVisualMs => VisualDurationMs > 0 ? VisualDurationMs : ReactionTypes.DefaultVisualDurationMs;
    public int EffectiveAudioMs => AudioDurationMs > 0 ? AudioDurationMs : ReactionTypes.DefaultAudioDurationMs;
    public int EffectiveTransparencyPct => Math.Clamp(TransparencyPct, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
    public int EffectiveMp3VolumePct => Math.Clamp(Mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
    public int EffectiveOverlaySizePct => Math.Clamp(OverlaySizePct, 5, 100);
    public int EffectiveOverlayOpacityPct => Math.Clamp(OverlayOpacityPct, 1, 100);
}

/// <summary>
/// Builds the self-contained HTML preview (same visual/overlay/timing rules as
/// host-overlay.js) and opens it in an Edge app window (or the default browser).
/// </summary>
public static class ReactionPreview
{
    public const string AutoplayFlag = "--autoplay-policy=no-user-gesture-required";
    public const string PreviewBackgroundResource = "ReactionManager.preview-bg.jpg";

    public static string PreviewDir => Path.Combine(Path.GetTempPath(), "ReelsLivePreview");

    public static string FileUrl(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

    private static readonly Lazy<string> PreviewBackgroundLazy = new(LoadPreviewBackground);

    /// <summary>
    /// Data URI (embedded JPEG) of the Instagram Reels desktop screenshot used as
    /// the preview window background; embedded so the exe stays self-contained.
    /// </summary>
    public static string PreviewBackgroundDataUri => PreviewBackgroundLazy.Value;

    private static string LoadPreviewBackground()
    {
        using var stream = typeof(ReactionPreview).Assembly.GetManifestResourceStream(PreviewBackgroundResource);
        if (stream is null) return "";
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
    }

    // Edge app window chrome around the page content, in CSS pixels, measured
    // on Windows with --app=... --window-size=W,H: innerWidth = W - 10 and
    // innerHeight = H - 33 (window borders + title bar are inside W,H).
    public const int EdgeChromeWidth = 10;
    public const int EdgeChromeHeight = 33;

    private static readonly Lazy<(int Width, int Height)> PreviewSizeLazy = new(LoadPreviewSize);

    private static (int Width, int Height) LoadPreviewSize()
    {
        try
        {
            using var stream = typeof(ReactionPreview).Assembly.GetManifestResourceStream(PreviewBackgroundResource);
            if (stream is not null)
            {
                using var img = Image.FromStream(stream);
                if (img.Width > 0 && img.Height > 0) return (img.Width, img.Height);
            }
        }
        catch { }
        return (2000, 993);
    }

    /// <summary>
    /// Native pixel size of the embedded Instagram Reels print. The preview is
    /// WYSIWYG over this print, so its proportion is the print's own proportion
    /// (2000:993, about 2.014:1) — not 16:9.
    /// </summary>
    public static (int Width, int Height) PreviewSize => PreviewSizeLazy.Value;

    /// <summary>Width / height of the preview composition (the print's real aspect).</summary>
    public static double PreviewAspect => PreviewSize.Width / (double)PreviewSize.Height;

    /// <summary>Largest page-content size with the preview's real proportion that fits the given area.</summary>
    public static (double Width, double Height) FitPreviewContent(double availWidth, double availHeight)
    {
        var aspect = PreviewAspect;
        if (!double.IsFinite(availWidth) || availWidth <= 0) availWidth = PreviewSize.Width;
        if (!double.IsFinite(availHeight) || availHeight <= 0) availHeight = PreviewSize.Height;
        return availWidth / availHeight > aspect
            ? (availHeight * aspect, availHeight)
            : (availWidth, availWidth / aspect);
    }

    /// <summary>Window text scale (Windows Settings > Accessibility > Text size); 1.0 when default/absent.</summary>
    public static double ReadTextScaleFactor()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            var raw = key?.GetValue("TextScaleFactor");
            if (raw is not null && int.TryParse(Convert.ToString(raw), out var pct) && pct > 0)
                return Math.Clamp(pct / 100.0, 1.0, 3.0);
        }
        catch { }
        return 1.0;
    }

    /// <summary>
    /// CSS pixels per physical pixel in the Edge app window: the display scale
    /// (DeviceDpi / 96) times the Windows text scale, which Edge also applies
    /// to page zoom (e.g. 175% display x 125% text = 2.1875). Edge's
    /// --window-size / --window-position are given in these CSS pixels.
    /// </summary>
    public static double EdgeScale(double dpiScale, double textScale)
    {
        var d = double.IsFinite(dpiScale) && dpiScale > 0 ? dpiScale : 1.0;
        var t = double.IsFinite(textScale) && textScale > 0 ? Math.Max(1.0, textScale) : 1.0;
        return d * t;
    }

    /// <summary>
    /// Outer Edge app window (position + size in Edge CSS pixels) so the page
    /// content opens as large as possible, centered, in the preview's full
    /// proportion, compensating for the Edge window chrome.
    /// </summary>
    public static (int X, int Y, int Width, int Height) FitPreviewWindow(int areaX, int areaY, int areaWidth, int areaHeight)
    {
        var chromeW = EdgeChromeWidth;
        var chromeH = EdgeChromeHeight;
        var availW = Math.Max(320.0, areaWidth - chromeW);
        var availH = Math.Max(180.0, areaHeight - chromeH);
        var (contentW, contentH) = FitPreviewContent(availW, availH);
        var outerW = Math.Min(areaWidth, (int)Math.Round(contentW) + chromeW);
        var outerH = Math.Min(areaHeight, (int)Math.Round(contentH) + chromeH);
        var x = areaX + Math.Max(0, (areaWidth - outerW) / 2);
        var y = areaY + Math.Max(0, (areaHeight - outerH) / 2);
        return (x, y, outerW, outerH);
    }

    /// <summary>
    /// Same as <see cref="FitPreviewWindow"/> for a physical-pixel working area
    /// (e.g. Screen.WorkingArea) with the display and text scales.
    /// </summary>
    public static (int X, int Y, int Width, int Height) FitPreviewWindowForScreen(
        int areaX, int areaY, int areaWidth, int areaHeight, double dpiScale, double textScale)
    {
        var scale = EdgeScale(dpiScale, textScale);
        var cssX = (int)Math.Round(areaX / scale);
        var cssY = (int)Math.Round(areaY / scale);
        var cssW = Math.Max(320, (int)Math.Round(areaWidth / scale));
        var cssH = Math.Max(180, (int)Math.Round(areaHeight / scale));
        return FitPreviewWindow(cssX, cssY, cssW, cssH);
    }

    private static string MediaCountSummary(List<PreviewMediaItem> items)
    {
        var videos = items.Count(PreviewSpec.IsVideoItem);
        var gifs = items.Count(i => !PreviewSpec.IsVideoItem(i) &&
                                    Path.GetExtension(i.Path ?? "").Equals(".gif", StringComparison.OrdinalIgnoreCase));
        var images = items.Count - videos - gifs;
        var parts = new List<string>();
        if (images > 0) parts.Add(images + (images == 1 ? " imagem" : " imagens"));
        if (gifs > 0) parts.Add(gifs + (gifs == 1 ? " GIF" : " GIFs"));
        if (videos > 0) parts.Add(videos + (videos == 1 ? " vídeo" : " vídeos"));
        var detail = parts.Count == 0 ? "" : " (" + string.Join(", ", parts) + ")";
        return items.Count + (items.Count == 1 ? " mídia" : " mídias") + detail;
    }

    public static string BuildHtml(PreviewSpec spec)
    {
        var label = string.IsNullOrWhiteSpace(spec.Label) ? "Reação" : spec.Label.Trim();
        var hasAudio = spec.HasAudio;
        var items = spec.ValidItems;
        var hasVisual = items.Count > 0;
        var hasVideo = items.Any(PreviewSpec.IsVideoItem);

        var media = new List<object>();
        foreach (var it in items)
        {
            var isVideo = PreviewSpec.IsVideoItem(it);
            // Same normalization/clamping as the manager and the runtime.
            var geo = new MediaItem { Path = it.Path, XPct = it.XPct, YPct = it.YPct, WPct = it.WPct, HPct = it.HPct };
            MediaGeometry.Normalize(geo);
            // Per-item transparency wins; otherwise inherit the reaction-level.
            var transpPct = Math.Clamp(it.TransparencyPct ?? spec.TransparencyPct,
                ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
            media.Add(new
            {
                url = FileUrl(it.Path),
                isVideo,
                xPct = geo.XPct,
                yPct = geo.YPct,
                wPct = geo.WPct,
                hPct = geo.HPct,
                muted = isVideo && it.Muted,
                volume = isVideo
                    ? Math.Clamp(it.VolumePct, ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct) / 100.0
                    : 1.0,
                opacity = (100 - transpPct) / 100.0
            });
        }

        var json = JsonSerializer.Serialize(new
        {
            label,
            hasVisual,
            hasVideo,
            media,
            audioUrl = hasAudio ? FileUrl(spec.AudioPath!) : "",
            overlayUrl = spec.HasOverlay ? FileUrl(spec.OverlayPath!) : "",
            visualMs = spec.EffectiveVisualMs,
            audioMs = spec.EffectiveAudioMs,
            opacity = (100 - spec.EffectiveTransparencyPct) / 100.0,
            mp3Volume = spec.EffectiveMp3VolumePct / 100.0,
            overlaySizePct = spec.EffectiveOverlaySizePct,
            overlayOpacity = spec.EffectiveOverlayOpacityPct / 100.0,
            displayName = ReactionTypes.DisplayName(hasAudio),
            hasAudio
        }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.Default });

        var summary = "Imagem/Vídeo " + ReactionTypes.FormatDuration(spec.EffectiveVisualMs) +
                      " · " + MediaCountSummary(items) +
                      (hasAudio
                          ? " · MP3 " + ReactionTypes.FormatDuration(spec.EffectiveAudioMs) + " (" + spec.EffectiveMp3VolumePct + "%)"
                          : " · sem MP3") +
                      (spec.HasOverlay ? " · overlay " + spec.EffectiveOverlaySizePct + "%" : " · sem overlay");

        return HtmlTemplate
            .Replace("__TITLE__", WebUtility.HtmlEncode("Pré-visualização — " + label))
            .Replace("__LABEL__", WebUtility.HtmlEncode(label))
            .Replace("__DISPLAY__", WebUtility.HtmlEncode(ReactionTypes.DisplayName(hasAudio)))
            .Replace("__SUMMARY__", WebUtility.HtmlEncode(summary))
            .Replace("__BG_URL__", PreviewBackgroundDataUri)
            .Replace("__CFG_JSON__", json);
    }

    public static string? FindEdge()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "Application", "msedge.exe")
        };
        return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }

    public static string BuildEdgeArguments(string htmlUrl, string profileDir, int width = 1280, int height = 664, int? windowX = null, int? windowY = null)
    {
        var pos = windowX is int x && windowY is int y ? $" --window-position={x},{y}" : "";
        return $"--app=\"{htmlUrl}\" --user-data-dir=\"{profileDir}\" {AutoplayFlag} --allow-file-access-from-files " +
               $"--no-first-run --no-default-browser-check --disable-features=Translate --window-size={width},{height}{pos}";
    }

    public static string WriteTempHtml(PreviewSpec spec, string? previewDir = null)
    {
        var dir = previewDir ?? PreviewDir;
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var old in Directory.GetFiles(dir, "preview-*.html"))
            {
                if (File.Exists(old) && File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-2))
                {
                    try { File.Delete(old); } catch { }
                }
            }
        }
        catch { }

        var safe = Slug.FromLabel(spec.Label ?? "");
        var path = Path.Combine(dir, $"preview-{safe}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.html");
        File.WriteAllText(path, BuildHtml(spec), new UTF8Encoding(false));
        return path;
    }

    /// <summary>
    /// Opens the preview window at its full proportion (the print's aspect),
    /// as large as the primary screen's working area allows. Returns the
    /// generated HTML path.
    /// </summary>
    public static string Open(PreviewSpec spec, Action<string>? log = null, double dpiScale = 1.0)
    {
        var htmlPath = WriteTempHtml(spec);
        var url = new Uri(htmlPath).AbsoluteUri;
        var edge = FindEdge();
        if (edge is not null)
        {
            try
            {
                var profileDir = Path.Combine(PreviewDir, "edge-profile");
                Directory.CreateDirectory(profileDir);
                var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
                var win = FitPreviewWindowForScreen(area.X, area.Y, area.Width, area.Height, dpiScale, ReadTextScaleFactor());
                Process.Start(new ProcessStartInfo
                {
                    FileName = edge,
                    Arguments = BuildEdgeArguments(url, profileDir, win.Width, win.Height, win.X, win.Y),
                    UseShellExecute = false
                });
                log?.Invoke("Pré-visualização aberta no Edge.");
                return htmlPath;
            }
            catch (Exception ex)
            {
                log?.Invoke("Não foi possível abrir o Edge para a pré-visualização: " + ex.Message);
            }
        }
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        log?.Invoke("Pré-visualização aberta no navegador padrão.");
        return htmlPath;
    }

    private const string HtmlTemplate = """
<!DOCTYPE html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>__TITLE__</title>
<style>
  html, body { margin: 0; padding: 0; width: 100%; height: 100%; overflow: hidden; }
  html { background-color: #0b0d12; }
  body {
    font-family: "Segoe UI", system-ui, -apple-system, sans-serif;
    color: #e5e7eb;
    /* Embedded Instagram Reels desktop screenshot behind all reaction layers. */
    background-color: #0b0d12;
    background-image: url("__BG_URL__");
    background-position: center center;
    background-size: cover;
    background-repeat: no-repeat;
    background-attachment: fixed;
  }
  /* Same fade layers + per-item geometry as extension-host/host-overlay.js. */
  .react-layer {
    position: fixed; inset: 0; z-index: 60;
    pointer-events: none; background: transparent; overflow: hidden;
    opacity: 0; visibility: hidden;
    transition: opacity .45s ease, visibility 0s linear .45s;
  }
  .react-layer.on {
    opacity: 1; visibility: visible;
    transition: opacity .45s ease, visibility 0s linear 0s;
  }
  .react-item-media {
    position: absolute; transform: translate(-50%, -50%);
    object-fit: contain; display: block;
    background: transparent; border: 0; outline: none;
    transition: opacity .45s ease;
  }
  .global-overlay {
    position: fixed; inset: 0; z-index: 70;
    display: flex; align-items: center; justify-content: center;
    pointer-events: none; background: transparent;
    opacity: 0; visibility: hidden;
    transition: opacity .45s ease, visibility 0s linear .45s;
  }
  .global-overlay.on {
    opacity: 1; visibility: visible;
    transition: opacity .45s ease, visibility 0s linear 0s;
  }
  .global-overlay-img {
    width: 100vw; height: 100vh; max-width: 100vw; max-height: 100vh;
    object-fit: fill; display: block; background: transparent; border: 0; outline: none;
    opacity: 1; pointer-events: none;
  }
  .pv-bar {
    position: fixed; left: 50%; bottom: 18px; transform: translateX(-50%);
    z-index: 90; display: flex; align-items: center; gap: 10px;
    max-width: calc(100vw - 32px);
    padding: 8px 12px; border-radius: 999px;
    background: rgba(15, 18, 26, .82); border: 1px solid rgba(255, 255, 255, .14);
    box-shadow: 0 8px 28px rgba(0, 0, 0, .45);
    opacity: .6; transition: opacity .2s ease;
    font-size: 13px; user-select: none;
  }
  .pv-bar:hover, .pv-bar:focus-within { opacity: 1; }
  .pv-title { font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 24vw; }
  .pv-status { color: #a7b0c0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 38vw; }
  .pv-btn {
    appearance: none; border: 1px solid rgba(255, 255, 255, .18); border-radius: 999px;
    background: rgba(255, 255, 255, .08); color: #f8fafc;
    font: inherit; font-weight: 600; padding: 6px 12px; cursor: pointer; white-space: nowrap;
  }
  .pv-btn:hover { background: rgba(255, 255, 255, .18); }
  .pv-btn.primary { background: #facc15; border-color: #facc15; color: #111827; }
  .pv-btn.primary:hover { background: #fde047; }
  .pv-tap {
    position: fixed; inset: 0; z-index: 95; display: none;
    align-items: center; justify-content: center;
    background: rgba(8, 10, 16, .72); cursor: pointer; border: 0; color: #f8fafc;
    font: inherit; font-size: 20px; font-weight: 700;
  }
  .pv-tap.on { display: flex; }
</style>
</head>
<body>
  <div class="react-layer" id="reactLayer"></div>
  <div class="global-overlay" id="globalOverlay">
    <img class="global-overlay-img" id="globalOverlayImg" alt="">
  </div>
  <div class="pv-bar" id="pvBar">
    <span class="pv-title" id="pvTitle">__LABEL__ — __DISPLAY__</span>
    <span class="pv-status" id="pvStatus">__SUMMARY__</span>
    <button type="button" class="pv-btn primary" id="btnReplay">↻ Repetir</button>
    <button type="button" class="pv-btn" id="btnClose">✕ Fechar</button>
  </div>
  <button type="button" class="pv-tap" id="pvTapStart">▶ Clique para reproduzir a pré-visualização</button>
  <script>
  (function () {
    'use strict';
    const CFG = __CFG_JSON__;
    const DEFAULT_MS = 5000;
    const layer = document.getElementById('reactLayer');
    const overlay = document.getElementById('globalOverlay');
    const overlayImg = document.getElementById('globalOverlayImg');
    const statusEl = document.getElementById('pvStatus');
    const tapStart = document.getElementById('pvTapStart');

    let active = false;
    let hiding = false;
    let visualActive = false;
    let audioPending = false;
    let seq = 0;
    let visualTimer = null;
    let safetyTimer = null;
    let cleanupTimer = null;
    let audioTimer = null;
    let audioEl = null;
    let visuals = [];

    function setStatus(text) { if (statusEl) statusEl.textContent = text || ''; }

    function clearTimers() {
      clearTimeout(visualTimer); visualTimer = null;
      clearTimeout(safetyTimer); safetyTimer = null;
      clearTimeout(cleanupTimer); cleanupTimer = null;
      clearTimeout(audioTimer); audioTimer = null;
    }

    function stopVisuals() {
      const list = visuals;
      visuals = [];
      list.forEach(function (v) {
        const el = v.el;
        try {
          if (v.cfg.isVideo) {
            el.onended = null;
            el.onerror = null;
            el.pause();
            el.loop = false;
            el.removeAttribute('src');
            el.load();
          } else {
            el.onerror = null;
            el.removeAttribute('src');
          }
          if (el.parentNode) el.parentNode.removeChild(el);
        } catch (e) {}
      });
    }

    function pauseVisuals() {
      visuals.forEach(function (v) {
        if (!v.cfg.isVideo) return;
        try { v.el.pause(); v.el.muted = true; } catch (e) {}
      });
    }

    function stopAudio() {
      const el = audioEl;
      audioEl = null;
      if (!el) return;
      try {
        el.onended = null;
        el.onerror = null;
        el.pause();
        el.currentTime = 0;
        el.removeAttribute('src');
        el.load();
      } catch (e) {}
    }

    function applyOverlayStyle() {
      if (!CFG.overlayUrl) return;
      const w = CFG.overlaySizePct + 'vw';
      const h = CFG.overlaySizePct + 'vh';
      overlayImg.style.width = w; overlayImg.style.height = h;
      overlayImg.style.maxWidth = w; overlayImg.style.maxHeight = h;
      overlayImg.style.opacity = String(CFG.overlayOpacity);
    }

    // The overlay follows the reaction visual: on while the visual is on screen,
    // off together with it when the visual duration ends.
    function syncOverlay() {
      if (!CFG.overlayUrl) { overlay.classList.remove('on'); return; }
      const on = active && visualActive && !hiding;
      if (on) {
        applyOverlayStyle();
        if (overlayImg.dataset.src !== CFG.overlayUrl) {
          overlayImg.dataset.src = CFG.overlayUrl;
          overlayImg.src = CFG.overlayUrl;
        }
      }
      overlay.classList.toggle('on', on);
    }

    function endPreview() {
      if (!active || hiding) return;
      hiding = true;
      visualActive = false;
      audioPending = false;
      layer.classList.remove('on');
      clearTimeout(visualTimer); visualTimer = null;
      clearTimeout(safetyTimer); safetyTimer = null;
      clearTimeout(cleanupTimer); cleanupTimer = null;
      clearTimeout(audioTimer); audioTimer = null;
      stopAudio();
      syncOverlay();
      const mySeq = seq;
      cleanupTimer = setTimeout(function () {
        cleanupTimer = null;
        if (seq !== mySeq) return;
        hiding = false;
        active = false;
        visualActive = false;
        audioPending = false;
        stopVisuals();
        syncOverlay();
        setStatus('Fim — clique em Repetir para ver de novo.');
      }, 520);
    }

    function finishVisual() {
      if (!active || !visualActive) return;
      visualActive = false;
      clearTimeout(visualTimer); visualTimer = null;
      layer.classList.remove('on');
      pauseVisuals();
      syncOverlay();
      if (!audioPending) { endPreview(); return; }
      setStatus('Imagem/vídeo e overlay sumiram; o MP3 continua até a duração áudio…');
      const mySeq = seq;
      clearTimeout(cleanupTimer);
      cleanupTimer = setTimeout(function () {
        cleanupTimer = null;
        if (seq !== mySeq || !active || visualActive) return;
        stopVisuals();
        syncOverlay();
      }, 520);
    }

    function finishAudio(mySeq) {
      if (mySeq != null && mySeq !== seq) return;
      if (!active) return;
      audioPending = false;
      clearTimeout(audioTimer); audioTimer = null;
      clearTimeout(safetyTimer); safetyTimer = null;
      if (!visualActive) endPreview();
      else setStatus('MP3 terminou; a imagem/vídeo continua até a duração imagem/vídeo.');
    }

    function showTapStart() {
      seq++;
      clearTimers();
      active = false;
      hiding = false;
      visualActive = false;
      audioPending = false;
      layer.classList.remove('on');
      syncOverlay();
      stopAudio();
      stopVisuals();
      tapStart.classList.add('on');
      setStatus('Reprodução automática bloqueada pelo navegador.');
    }

    function startAudio(audioMs, mySeq) {
      try {
        const el = new Audio();
        audioEl = el;
        el.preload = 'auto';
        const volume = Number(CFG.mp3Volume);
        el.volume = Number.isFinite(volume) ? Math.max(0, Math.min(1, volume)) : 1;
        el.onended = function () {
          if (seq === mySeq) finishAudio(mySeq);
        };
        el.onerror = function () {
          if (seq === mySeq && active) {
            setStatus('Não foi possível carregar o MP3.');
            stopAudio();
            finishAudio(mySeq);
          }
        };
        el.src = CFG.audioUrl;
        audioTimer = setTimeout(function () {
          audioTimer = null;
          if (seq !== mySeq || !active) return;
          stopAudio();
          finishAudio(mySeq);
        }, audioMs);
        const p = el.play();
        if (p && typeof p.catch === 'function') {
          p.catch(function () {
            if (seq !== mySeq || !active) return;
            showTapStart();
          });
        }
      } catch (e) {
        showTapStart();
      }
    }

    function startPreview() {
      if (!CFG.hasVisual || !CFG.media || !CFG.media.length) {
        setStatus('Escolha uma imagem, GIF ou vídeo para pré-visualizar.');
        return;
      }
      clearTimers();
      seq++;
      const mySeq = seq;
      stopAudio();
      stopVisuals();
      hiding = false;
      active = true;
      visualActive = true;
      audioPending = !!CFG.hasAudio;
      tapStart.classList.remove('on');

      // One positioned element per media item (image/GIF/video), last on top.
      CFG.media.forEach(function (m) {
        const el = document.createElement(m.isVideo ? 'video' : 'img');
        el.className = 'react-item-media';
        el.style.left = m.xPct + '%';
        el.style.top = m.yPct + '%';
        const w = m.wPct + 'vw';
        const h = m.hPct + 'vh';
        el.style.width = w;
        // height: auto + max-height lets the media keep its own aspect inside
        // the box (never bigger than the box, no letterbox).
        el.style.height = 'auto';
        el.style.maxWidth = w;
        el.style.maxHeight = h;
        el.style.opacity = String(typeof m.opacity === 'number' ? m.opacity : CFG.opacity);
        if (m.isVideo) {
          el.playsInline = true;
          el.setAttribute('playsinline', '');
          el.preload = 'auto';
          el.loop = !!m.muted;
          el.muted = !!m.muted;
          el.volume = Math.max(0, Math.min(1, Number(m.volume)));
          el.onended = function () {
            if (!m.muted && seq === mySeq && active && visualActive) finishVisual();
          };
          el.onerror = function () {
            if (seq === mySeq && active && visualActive) {
              setStatus('Não foi possível carregar um vídeo.');
              endPreview();
            }
          };
          layer.appendChild(el);
          visuals.push({ el: el, cfg: m });
          try {
            el.src = m.url;
            el.currentTime = 0;
            const p = el.play();
            if (p && typeof p.catch === 'function') {
              p.catch(function () {
                if (seq !== mySeq || !active) return;
                if (!m.muted) showTapStart();
              });
            }
          } catch (e) {
            if (seq === mySeq && active) showTapStart();
          }
        } else {
          el.alt = '';
          el.onerror = function () {
            if (seq === mySeq && active && visualActive) {
              setStatus('Não foi possível carregar a imagem/GIF.');
              endPreview();
            }
          };
          el.src = m.url;
          layer.appendChild(el);
          visuals.push({ el: el, cfg: m });
        }
      });
      layer.classList.add('on');
      syncOverlay();
      setStatus('Reproduzindo…');

      const visualMs = CFG.visualMs > 0 ? CFG.visualMs : DEFAULT_MS;
      const audioMs = CFG.audioMs > 0 ? CFG.audioMs : DEFAULT_MS;

      if (CFG.hasAudio && CFG.audioUrl) {
        startAudio(audioMs, mySeq);
        // Same safety net as the host runtime: never outlive max(visual, audio).
        safetyTimer = setTimeout(function () {
          safetyTimer = null;
          if (seq !== mySeq || !active) return;
          finishVisual();
          finishAudio(mySeq);
        }, Math.max(visualMs, audioMs));
      }
      visualTimer = setTimeout(function () {
        visualTimer = null;
        if (seq === mySeq && active && visualActive) finishVisual();
      }, visualMs);
    }

    function closePreview() {
      try { window.close(); } catch (e) {}
    }

    document.getElementById('btnReplay').addEventListener('click', startPreview);
    document.getElementById('btnClose').addEventListener('click', closePreview);
    tapStart.addEventListener('click', startPreview);
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') closePreview();
      else if (e.key === 'r' || e.key === 'R') startPreview();
    });

    function boot() { setTimeout(startPreview, 80); }
    if (document.readyState === 'complete') boot();
    else window.addEventListener('load', boot);
  })();
  </script>
</body>
</html>
""";
}
