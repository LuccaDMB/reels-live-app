namespace ReactionManager;

/// <summary>
/// Placement geometry for reaction media items, in percentages of the host
/// viewport. X/Y are the center of the media box (0-100), W/H are its width and
/// height (5-100). A box is always kept fully inside the viewport, so its
/// center is clamped to [W/2, 100 - W/2] (same for Y/H).
/// </summary>
public static class MediaGeometry
{
    public const double DefaultXPct = 50;
    public const double DefaultYPct = 50;
    public const double DefaultWPct = 100;
    public const double DefaultHPct = 100;
    public const double MinSizePct = 5;
    public const double MaxSizePct = 100;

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
