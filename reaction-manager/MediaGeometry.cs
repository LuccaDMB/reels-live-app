namespace ReactionManager;

/// <summary>
/// Placement geometry for reaction media items, in percentages of the host
/// viewport. X/Y are the center of the media box (0-100), W/H are its width and
/// height (5-100). A box is always kept fully inside the viewport, so its
/// center is clamped to [W/2, 100 - W/2] (same for Y/H).
///
/// Boxes are aspect-locked: the box's W/H percentage ratio must match the
/// media's real aspect ratio, so the box is never bigger than the media it
/// surrounds (no pillarbox/letterbox inside the box). The stage and the host
/// viewport are treated as 16:9, so for a media with pixel aspect `a`
/// (W/H), the box percentage ratio must be `a / ViewportAspect`.
/// </summary>
public static class MediaGeometry
{
    public const double DefaultXPct = 50;
    public const double DefaultYPct = 50;
    public const double DefaultWPct = 100;
    public const double DefaultHPct = 100;
    public const double MinSizePct = 5;
    public const double MaxSizePct = 100;

    // Reference viewport aspect (stage is 384x216, the host window is 16:9).
    public const double ViewportAspect = 16.0 / 9.0;
    // Safe W/H ratio range so that min size constraints are satisfiable.
    public const double MinPctAspect = MinSizePct / MaxSizePct;
    public const double MaxPctAspect = MaxSizePct / MinSizePct;

    public static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static double ClampSize(double value) =>
        !double.IsFinite(value) ? DefaultWPct : Math.Clamp(Round(value), MinSizePct, MaxSizePct);

    public static double ClampXPct(double xPct, double wPct)
    {
        var w = ClampSize(wPct);
        var x = double.IsFinite(xPct) ? xPct : DefaultXPct;
        return Round(Math.Clamp(x, w / 2, 100 - w / 2));
    }

    public static double ClampYPct(double yPct, double hPct)
    {
        var h = ClampSize(hPct);
        var y = double.IsFinite(yPct) ? yPct : DefaultYPct;
        return Round(Math.Clamp(y, h / 2, 100 - h / 2));
    }

    public static void Normalize(MediaItem item)
    {
        item.WPct = ClampSize(item.WPct);
        item.HPct = ClampSize(item.HPct);
        item.XPct = ClampXPct(item.XPct, item.WPct);
        item.YPct = ClampYPct(item.YPct, item.HPct);
    }

    public static void MoveTo(MediaItem item, double xPct, double yPct)
    {
        item.XPct = ClampXPct(xPct, item.WPct);
        item.YPct = ClampYPct(yPct, item.HPct);
    }

    public static void Resize(MediaItem item, double wPct, double hPct)
    {
        item.WPct = ClampSize(wPct);
        item.HPct = ClampSize(hPct);
        item.XPct = ClampXPct(item.XPct, item.WPct);
        item.YPct = ClampYPct(item.YPct, item.HPct);
    }

    public static void ResizeUniform(MediaItem item, double sizePct)
    {
        var size = ClampSize(sizePct);
        item.WPct = size;
        item.HPct = size;
        item.XPct = ClampXPct(item.XPct, size);
        item.YPct = ClampYPct(item.YPct, size);
    }

    /// <summary>Current box W/H ratio (percent), used when the media aspect is unknown.</summary>
    public static double CurrentPctAspect(MediaItem item) =>
        item.WPct / Math.Max(MinSizePct, item.HPct);

    /// <summary>Percentage W/H ratio that makes the box pixel aspect match the media aspect.</summary>
    public static double PctAspectForMedia(double mediaAspect) => mediaAspect / ViewportAspect;

    /// <summary>Box W/H ratio required to match a media with the given pixel aspect.</summary>
    public static double ClampPctAspect(double pctAspect) =>
        !double.IsFinite(pctAspect) ? 1.0 : Math.Clamp(pctAspect, MinPctAspect, MaxPctAspect);

    /// <summary>Largest box with ratio <paramref name="pctAspect"/> that fits in maxWPct x maxHPct.</summary>
    public static (double W, double H) FitBox(double pctAspect, double maxWPct, double maxHPct)
    {
        var maxW = ClampSize(maxWPct);
        var maxH = ClampSize(maxHPct);
        var aspect = ClampPctAspect(pctAspect);
        double w, h;
        if (maxW / maxH >= aspect)
        {
            h = maxH;
            w = Math.Min(maxW, h * aspect);
        }
        else
        {
            w = maxW;
            h = Math.Min(maxH, w / aspect);
        }
        w = Round(Math.Clamp(Math.Max(MinSizePct, Math.Min(w, maxW)), MinSizePct, maxW));
        h = Round(Math.Clamp(Math.Max(MinSizePct, Math.Min(h, maxH)), MinSizePct, maxH));
        return (w, h);
    }

    /// <summary>
    /// Locks an item's box to the media aspect: the box can never be bigger
    /// than the current box (it only shrinks), keeping the center.
    /// </summary>
    public static void TightenToAspect(MediaItem item, double pctAspect)
    {
        var aspect = ClampPctAspect(pctAspect);
        var w = item.WPct;
        var h = item.HPct;
        if (w / h > aspect) w = Math.Min(w, h * aspect);
        else h = Math.Min(h, w / aspect);
        // Never bigger than before, never below the minimum.
        w = Round(Math.Clamp(Math.Max(MinSizePct, Math.Min(w, item.WPct)), MinSizePct, item.WPct));
        h = Round(Math.Clamp(Math.Max(MinSizePct, Math.Min(h, item.HPct)), MinSizePct, item.HPct));
        item.WPct = w;
        item.HPct = h;
        Normalize(item);
    }

    /// <summary>Resizes the item to the largest aspect-correct box with max dimension <= sizePct (presets).</summary>
    public static void ResizeUniformToAspect(MediaItem item, double pctAspect, double sizePct)
    {
        var max = ClampSize(sizePct);
        var (w, h) = FitBox(pctAspect, max, max);
        item.WPct = w;
        item.HPct = h;
        item.XPct = ClampXPct(item.XPct, w);
        item.YPct = ClampYPct(item.YPct, h);
    }

    /// <summary>Handle used by the stage resize drag.</summary>
    public enum BoxHandle { None, N, S, E, W, NE, NW, SE, SW }

    /// <summary>
    /// Aspect-locked resize: the new box keeps ratio <paramref name="pctAspect"/>
    /// and is anchored to the opposite edge/corner of the dragged handle.
    /// Edge handles are driven by the pointer along their own axis (the other
    /// axis keeps the center); corner handles keep the opposite corner fixed
    /// and follow whichever axis the pointer moved farther.
    /// </summary>
    public static void ResizeLocked(MediaItem item, double pctAspect, BoxHandle handle, double px, double py)
    {
        if (handle == BoxHandle.None) return;
        var aspect = ClampPctAspect(pctAspect);
        var left = item.XPct - item.WPct / 2.0;
        var top = item.YPct - item.HPct / 2.0;
        var right = left + item.WPct;
        var bottom = top + item.HPct;
        var cx = (left + right) / 2.0;
        var cy = (top + bottom) / 2.0;

        // Smallest aspect-correct box that still respects the 5% minimum.
        var minW = Math.Max(MinSizePct, MinSizePct * aspect);
        var minH = Math.Max(MinSizePct, MinSizePct / aspect);

        double w, h;
        switch (handle)
        {
            case BoxHandle.E:
            case BoxHandle.W:
            {
                // Horizontal edges: pointer x drives the width; vertical center fixed.
                var roomX = handle == BoxHandle.E ? 100.0 - left : right;
                var roomY = 2.0 * Math.Min(cy, 100.0 - cy);
                var maxW = Math.Max(minW, Math.Min(roomX, roomY * aspect));
                var dx = handle == BoxHandle.E ? px - left : right - px;
                w = Math.Clamp(dx, minW, maxW);
                h = w / aspect;
                break;
            }
            case BoxHandle.N:
            case BoxHandle.S:
            {
                // Vertical edges: pointer y drives the height; horizontal center fixed.
                var roomY = handle == BoxHandle.N ? bottom : 100.0 - top;
                var roomX = 2.0 * Math.Min(cx, 100.0 - cx);
                var maxH = Math.Max(minH, Math.Min(roomY, roomX / aspect));
                var dy = handle == BoxHandle.N ? bottom - py : py - top;
                h = Math.Clamp(dy, minH, maxH);
                w = h * aspect;
                break;
            }
            default:
            {
                // Corners: the opposite corner stays fixed.
                double dx, dy, roomX, roomY;
                switch (handle)
                {
                    case BoxHandle.SE:
                        dx = px - left; dy = py - top; roomX = 100.0 - left; roomY = 100.0 - top; break;
                    case BoxHandle.SW:
                        dx = right - px; dy = py - top; roomX = right; roomY = 100.0 - top; break;
                    case BoxHandle.NW:
                        dx = right - px; dy = bottom - py; roomX = right; roomY = bottom; break;
                    default: // NE
                        dx = px - left; dy = bottom - py; roomX = 100.0 - left; roomY = bottom; break;
                }
                var maxW = Math.Max(minW, Math.Min(roomX, roomY * aspect));
                var maxH = Math.Max(minH, maxW / aspect);
                if (Math.Abs(dx) >= Math.Abs(dy) * aspect)
                {
                    w = Math.Clamp(dx, minW, maxW);
                    h = w / aspect;
                }
                else
                {
                    h = Math.Clamp(dy, minH, maxH);
                    w = h * aspect;
                }
                break;
            }
        }

        // Place the new box anchored to the opposite edge/corner, then clamp.
        double newLeft, newTop;
        switch (handle)
        {
            case BoxHandle.E:
                newLeft = left; newTop = cy - h / 2.0; break;
            case BoxHandle.W:
                newLeft = right - w; newTop = cy - h / 2.0; break;
            case BoxHandle.SE:
                newLeft = left; newTop = top; break;
            case BoxHandle.SW:
                newLeft = right - w; newTop = top; break;
            case BoxHandle.NE:
                newLeft = left; newTop = bottom - h; break;
            case BoxHandle.NW:
                newLeft = right - w; newTop = bottom - h; break;
            case BoxHandle.N:
                newLeft = cx - w / 2.0; newTop = bottom - h; break;
            default: // S
                newLeft = cx - w / 2.0; newTop = top; break;
        }

        item.WPct = ClampSize(w);
        item.HPct = ClampSize(h);
        item.XPct = ClampXPct(newLeft + item.WPct / 2.0, item.WPct);
        item.YPct = ClampYPct(newTop + item.HPct / 2.0, item.HPct);
    }

    // ------------------------------------------------------------------ positions
    /// <summary>Positions the whole box: center, left, right, top, bottom or a corner.</summary>
    public static void Place(MediaItem item, string position)
    {
        var w = ClampSize(item.WPct);
        var h = ClampSize(item.HPct);
        var left = w / 2;
        var right = 100 - w / 2;
        var top = h / 2;
        var bottom = 100 - h / 2;
        var (x, y) = (position ?? "").Trim().ToLowerInvariant() switch
        {
            "left" or "esquerda" => (left, 50.0),
            "right" or "direita" => (right, 50.0),
            "top" or "topo" => (50.0, top),
            "bottom" or "embaixo" => (50.0, bottom),
            "top-left" or "canto-superior-esquerdo" => (left, top),
            "top-right" or "canto-superior-direito" => (right, top),
            "bottom-left" or "canto-inferior-esquerdo" => (left, bottom),
            "bottom-right" or "canto-inferior-direito" => (right, bottom),
            _ => (50.0, 50.0)
        };
        item.XPct = ClampXPct(x, w);
        item.YPct = ClampYPct(y, h);
    }

    /// <summary>Human-readable stage location for the selected item label.</summary>
    public static string DescribePosition(MediaItem item)
    {
        var w = ClampSize(item.WPct);
        var h = ClampSize(item.HPct);
        var x = ClampXPct(item.XPct, w);
        var y = ClampYPct(item.YPct, h);
        const double eps = 0.75;
        var horizontal = Math.Abs(x - 50) <= eps ? "centro" : x < 50 ? "esquerda" : "direita";
        var vertical = Math.Abs(y - 50) <= eps ? "centro" : y < 50 ? "topo" : "embaixo";
        if (horizontal == "centro" && vertical == "centro") return "centro";
        if (horizontal == "centro") return vertical;
        if (vertical == "centro") return horizontal;
        return vertical + " · " + horizontal;
    }
}
