using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ReactionManager;

/// <summary>
/// Small placement stage shown in the reaction editor. Each media item is drawn
/// as a box over a miniature of the host viewport; the selected box can be
/// dragged (position) and resized through its eight handles. Geometry is stored
/// in the same percentages consumed by the runtime (xPct/yPct = box center,
/// wPct/hPct = box size, all relative to the viewport).
/// </summary>
public sealed class MediaStageControl : Control
{
    private enum DragMode { None, Move, N, S, E, W, NE, NW, SE, SW }

    private const int HandleSize = 9;
    private const int HandleHit = 7;
    private const double MinSizePct = MediaGeometry.MinSizePct;
    private const double SnapEps = 1.0;

    private readonly List<MediaItem> _items;
    private readonly Dictionary<string, Image?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Pen _borderPen = new(Color.FromArgb(70, 80, 98), 1f);
    private readonly Pen _guidePen = new(Color.FromArgb(42, 50, 64), 1f);
    private readonly Pen _boxPen = new(Color.FromArgb(130, 148, 172), 1.25f) { DashStyle = DashStyle.Dash };
    private readonly Pen _selectedPen = new(Color.FromArgb(250, 204, 21), 2.25f);
    private readonly SolidBrush _stageBrush = new(Color.FromArgb(16, 19, 26));
    private readonly SolidBrush _videoBrush = new(Color.FromArgb(34, 40, 54));
    private readonly SolidBrush _boxFill = new(Color.FromArgb(22, 28, 40));
    private readonly SolidBrush _handleBrush = new(Color.White);
    private readonly SolidBrush _badgeBrush = new(Color.FromArgb(225, 12, 16, 24));
    private readonly SolidBrush _badgeText = new(Color.FromArgb(240, 244, 250));
    private readonly SolidBrush _hintBrush = new(Color.FromArgb(110, 122, 142));
    private readonly Font _badgeFont;
    private readonly Font _hintFont;

    private int _selectedIndex = -1;
    private DragMode _drag = DragMode.None;
    private Point _dragStartPx;
    private double _origXPct, _origYPct, _origWPct, _origHPct;
    private double _grabDxPct, _grabDyPct;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<MediaItem, string?>? SourceResolver { get; set; }

    public event EventHandler? SelectionChanged;
    public event EventHandler? ItemsChanged;

    public MediaStageControl(List<MediaItem> items)
    {
        _items = items;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        BackColor = Color.FromArgb(16, 19, 26);
        AccessibleName = "Área de posicionamento das mídias";
        AccessibleDescription = "Arraste a mídia para mudar a posição e use as alças para redimensionar.";
        _badgeFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        _hintFont = new Font("Segoe UI", 7.5f, FontStyle.Regular);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var clamped = value >= 0 && value < _items.Count ? value : -1;
            if (_selectedIndex == clamped) return;
            _selectedIndex = clamped;
            Invalidate();
        }
    }

    public void InvalidateMedia()
    {
        foreach (var img in _imageCache.Values) img?.Dispose();
        _imageCache.Clear();
        Invalidate();
    }

    public void RefreshView()
    {
        if (_selectedIndex >= _items.Count) _selectedIndex = _items.Count - 1;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var img in _imageCache.Values) img?.Dispose();
            _imageCache.Clear();
            _borderPen.Dispose();
            _guidePen.Dispose();
            _boxPen.Dispose();
            _selectedPen.Dispose();
            _stageBrush.Dispose();
            _videoBrush.Dispose();
            _boxFill.Dispose();
            _handleBrush.Dispose();
            _badgeBrush.Dispose();
            _badgeText.Dispose();
            _hintBrush.Dispose();
            _badgeFont.Dispose();
            _hintFont.Dispose();
        }
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ coords
    private RectangleF ItemBoxPx(MediaItem m)
    {
        var w = Math.Max(1, ClientSize.Width);
        var h = Math.Max(1, ClientSize.Height);
        var x = (float)((m.XPct - m.WPct / 2) / 100.0 * w);
        var y = (float)((m.YPct - m.HPct / 2) / 100.0 * h);
        var bw = (float)(m.WPct / 100.0 * w);
        var bh = (float)(m.HPct / 100.0 * h);
        return new RectangleF(x, y, Math.Max(1, bw), Math.Max(1, bh));
    }

    private static PointF[] HandlePoints(RectangleF r) => new[]
    {
        new PointF(r.Left, r.Top), new PointF(r.Left + r.Width / 2, r.Top), new PointF(r.Right, r.Top),
        new PointF(r.Right, r.Top + r.Height / 2), new PointF(r.Right, r.Bottom),
        new PointF(r.Left + r.Width / 2, r.Bottom), new PointF(r.Left, r.Bottom),
        new PointF(r.Left, r.Top + r.Height / 2)
    };

    private static readonly DragMode[] HandleModes =
    {
        DragMode.NW, DragMode.N, DragMode.NE, DragMode.E, DragMode.SE, DragMode.S, DragMode.SW, DragMode.W
    };

    private DragMode HitHandle(Point p, RectangleF r)
    {
        var pts = HandlePoints(r);
        // Inflate the effective hit area for tiny boxes so handles stay usable.
        var hit = Math.Max(HandleHit, Math.Min(HandleHit + 5, Math.Min(r.Width, r.Height) / 3f));
        for (var i = 0; i < pts.Length; i++)
        {
            if (Math.Abs(p.X - pts[i].X) <= hit && Math.Abs(p.Y - pts[i].Y) <= hit) return HandleModes[i];
        }
        return DragMode.None;
    }

    private int HitItem(Point p)
    {
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            if (ItemBoxPx(_items[i]).Contains(p)) return i;
        }
        return -1;
    }

    private double PctX(double px) => ClientSize.Width <= 0 ? 50 : px / ClientSize.Width * 100.0;
    private double PctY(double py) => ClientSize.Height <= 0 ? 50 : py / ClientSize.Height * 100.0;

    // --------------------------------------------------------------- interaction
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
        {
            var handle = HitHandle(e.Location, ItemBoxPx(_items[_selectedIndex]));
            if (handle != DragMode.None)
            {
                BeginDrag(_items[_selectedIndex], handle, e.Location);
                return;
            }
        }

        var hit = HitItem(e.Location);
        if (hit < 0)
        {
            if (_selectedIndex != -1)
            {
                _selectedIndex = -1;
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
            return;
        }
        if (hit != _selectedIndex)
        {
            _selectedIndex = hit;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
        var item = _items[hit];
        _grabDxPct = PctX(e.X) - item.XPct;
        _grabDyPct = PctY(e.Y) - item.YPct;
        BeginDrag(item, DragMode.Move, e.Location);
    }

    private void BeginDrag(MediaItem item, DragMode mode, Point location)
    {
        _drag = mode;
        _dragStartPx = location;
        _origXPct = item.XPct;
        _origYPct = item.YPct;
        _origWPct = item.WPct;
        _origHPct = item.HPct;
        Capture = true;
        UpdateCursor(mode);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == DragMode.None || _selectedIndex < 0 || _selectedIndex >= _items.Count)
        {
            UpdateHoverCursor(e.Location);
            return;
        }
        var item = _items[_selectedIndex];
        if (_drag == DragMode.Move)
        {
            var x = PctX(e.X) - _grabDxPct;
            var y = PctY(e.Y) - _grabDyPct;
            // Gentle snapping to the center lines.
            if (Math.Abs(x - 50) <= SnapEps) x = 50;
            if (Math.Abs(y - 50) <= SnapEps) y = 50;
            MediaGeometry.MoveTo(item, x, y);
        }
        else
        {
            // Resize from the original geometry using the dragged handle edges.
            var left = _origXPct - _origWPct / 2;
            var right = _origXPct + _origWPct / 2;
            var top = _origYPct - _origHPct / 2;
            var bottom = _origYPct + _origHPct / 2;
            var mx = Math.Clamp(PctX(e.X), 0, 100);
            var my = Math.Clamp(PctY(e.Y), 0, 100);

            if (_drag is DragMode.W or DragMode.NW or DragMode.SW)
                left = Math.Clamp(mx, 0, right - MinSizePct);
            if (_drag is DragMode.E or DragMode.NE or DragMode.SE)
                right = Math.Clamp(mx, left + MinSizePct, 100);
            if (_drag is DragMode.N or DragMode.NW or DragMode.NE)
                top = Math.Clamp(my, 0, bottom - MinSizePct);
            if (_drag is DragMode.S or DragMode.SW or DragMode.SE)
                bottom = Math.Clamp(my, top + MinSizePct, 100);

            // Snap the moved edge to the center lines / borders.
            if (_drag is DragMode.W or DragMode.NW or DragMode.SW)
            {
                if (Math.Abs(left - 0) <= SnapEps) left = 0;
                if (Math.Abs((left + right) / 2 - 50) <= SnapEps) left = 50 - (right - 50);
            }
            if (_drag is DragMode.E or DragMode.NE or DragMode.SE)
            {
                if (Math.Abs(right - 100) <= SnapEps) right = 100;
                if (Math.Abs((left + right) / 2 - 50) <= SnapEps) right = 50 + (50 - left);
            }
            if (_drag is DragMode.N or DragMode.NW or DragMode.NE)
            {
                if (Math.Abs(top - 0) <= SnapEps) top = 0;
                if (Math.Abs((top + bottom) / 2 - 50) <= SnapEps) top = 50 - (bottom - 50);
            }
            if (_drag is DragMode.S or DragMode.SW or DragMode.SE)
            {
                if (Math.Abs(bottom - 100) <= SnapEps) bottom = 100;
                if (Math.Abs((top + bottom) / 2 - 50) <= SnapEps) bottom = 50 + (50 - top);
            }

            var w = Math.Max(MinSizePct, right - left);
            var h = Math.Max(MinSizePct, bottom - top);
            var cx = left + w / 2;
            var cy = top + h / 2;
            item.WPct = MediaGeometry.ClampSize(w);
            item.HPct = MediaGeometry.ClampSize(h);
            item.XPct = MediaGeometry.ClampXPct(cx, item.WPct);
            item.YPct = MediaGeometry.ClampYPct(cy, item.HPct);
        }
        Invalidate();
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag == DragMode.None) return;
        _drag = DragMode.None;
        Capture = false;
        UpdateHoverCursor(e.Location);
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) _drag = DragMode.None;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_drag == DragMode.None && !Focused) Cursor = Cursors.Default;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_selectedIndex < 0 || _selectedIndex >= _items.Count) return;
        var step = e.Shift ? 5.0 : 0.5;
        var item = _items[_selectedIndex];
        var handled = true;
        switch (e.KeyCode)
        {
            case Keys.Left: MediaGeometry.MoveTo(item, item.XPct - step, item.YPct); break;
            case Keys.Right: MediaGeometry.MoveTo(item, item.XPct + step, item.YPct); break;
            case Keys.Up: MediaGeometry.MoveTo(item, item.XPct, item.YPct - step); break;
            case Keys.Down: MediaGeometry.MoveTo(item, item.XPct, item.YPct + step); break;
            default: handled = false; break;
        }
        if (!handled) return;
        e.Handled = true;
        Invalidate();
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateHoverCursor(Point p)
    {
        if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
        {
            var handle = HitHandle(p, ItemBoxPx(_items[_selectedIndex]));
            if (handle != DragMode.None) { UpdateCursor(handle); return; }
        }
        Cursor = HitItem(p) >= 0 ? Cursors.SizeAll : Cursors.Default;
    }

    private void UpdateCursor(DragMode mode)
    {
        Cursor = mode switch
        {
            DragMode.NW or DragMode.SE => Cursors.SizeNWSE,
            DragMode.NE or DragMode.SW => Cursors.SizeNESW,
            DragMode.N or DragMode.S => Cursors.SizeNS,
            DragMode.E or DragMode.W => Cursors.SizeWE,
            DragMode.Move => Cursors.SizeAll,
            _ => Cursors.Default
        };
    }

    // ------------------------------------------------------------------ painting
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var bounds = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));

        g.FillRectangle(_stageBrush, bounds);

        // Viewport guides: rule of thirds + center cross.
        for (var i = 1; i <= 2; i++)
        {
            var gx = bounds.Width * i / 3f;
            var gy = bounds.Height * i / 3f;
            g.DrawLine(_guidePen, gx, 0, gx, bounds.Height);
            g.DrawLine(_guidePen, 0, gy, bounds.Width, gy);
        }
        g.DrawLine(_guidePen, bounds.Width / 2f - 6, bounds.Height / 2f, bounds.Width / 2f + 6, bounds.Height / 2f);
        g.DrawLine(_guidePen, bounds.Width / 2f, bounds.Height / 2f - 6, bounds.Width / 2f, bounds.Height / 2f + 6);

        if (_items.Count == 0)
        {
            using var empty = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Adicione uma imagem, GIF ou vídeo\npara posicionar aqui", _hintFont, _hintBrush,
                new RectangleF(0, 0, bounds.Width, bounds.Height), empty);
        }

        for (var i = 0; i < _items.Count; i++)
        {
            DrawItem(g, _items[i], i, i == _selectedIndex, bounds);
        }

        g.DrawRectangle(_borderPen, bounds);
        if (Focused && _drag == DragMode.None)
        {
            // Subtle focus hint (keyboard arrows nudge the selected media).
            using var focusPen = new Pen(Color.FromArgb(90, 250, 204, 21), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focusPen, 1, 1, bounds.Width - 2, bounds.Height - 2);
        }
    }

    private void DrawItem(Graphics g, MediaItem item, int index, bool selected, Rectangle bounds)
    {
        var r = ItemBoxPx(item);
        // Keep drawing inside the stage.
        var clip = RectangleF.Intersect(r, new RectangleF(0, 0, bounds.Width + 1, bounds.Height + 1));
        if (clip.Width <= 1 || clip.Height <= 1) return;

        g.FillRectangle(_boxFill, r);
        var state = g.Save();
        g.SetClip(clip);
        // Real miniature: the image/GIF itself or an actual still frame of the
        // video, always fitted with object-fit: contain so the media keeps its
        // own proportions inside the placement box.
        var img = LoadVisual(item);
        if (img is not null)
        {
            DrawImageContained(g, img, r);
        }
        else if (item.IsVideo || item.Mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
        {
            DrawVideoPlaceholder(g, r, item, index);
        }
        else
        {
            DrawFilePlaceholder(g, r, item, index);
        }
        g.Restore(state);

        g.DrawRectangle(selected ? _selectedPen : _boxPen, r.X, r.Y, r.Width, r.Height);
        DrawBadge(g, item, index, r, bounds);

        if (selected)
        {
            var pts = HandlePoints(r);
            var hs = HandleSize;
            foreach (var p in pts)
            {
                var hr = new RectangleF(p.X - hs / 2f, p.Y - hs / 2f, hs, hs);
                g.FillRectangle(_handleBrush, hr);
                g.DrawRectangle(_selectedPen, hr.X, hr.Y, hr.Width, hr.Height);
            }
        }
    }

    // Same as CSS object-fit: contain inside the item box (keeps true proportions).
    private static void DrawImageContained(Graphics g, Image img, RectangleF box)
    {
        if (img.Width <= 0 || img.Height <= 0) return;
        var scale = Math.Min(box.Width / img.Width, box.Height / img.Height);
        var iw = img.Width * scale;
        var ih = img.Height * scale;
        var dest = new RectangleF(box.X + (box.Width - iw) / 2f, box.Y + (box.Height - ih) / 2f, iw, ih);
        var oldInterp = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        try
        {
            using var attr = new ImageAttributes();
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(img, Rectangle.Round(dest), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attr);
        }
        finally
        {
            g.InterpolationMode = oldInterp;
        }
    }

    private void DrawVideoPlaceholder(Graphics g, RectangleF r, MediaItem item, int index)
    {
        g.FillRectangle(_videoBrush, r);
        // Dashed "screen" inside the box so the user sees it is a video frame.
        var c = new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f);
        var s = Math.Min(r.Width, r.Height) * 0.18f;
        s = Math.Clamp(s, 5f, 18f);
        var tri = new[]
        {
            new PointF(c.X - s * 0.55f, c.Y - s),
            new PointF(c.X - s * 0.55f, c.Y + s),
            new PointF(c.X + s * 0.9f, c.Y)
        };
        using var triBrush = new SolidBrush(Color.FromArgb(215, 235, 240, 250));
        g.FillPolygon(triBrush, tri);
    }

    private void DrawFilePlaceholder(Graphics g, RectangleF r, MediaItem item, int index)
    {
        DrawVideoPlaceholder(g, r, item, index);
    }

    private void DrawBadge(Graphics g, MediaItem item, int index, RectangleF box, Rectangle bounds)
    {
        var name = string.IsNullOrWhiteSpace(item.Path) ? Path.GetFileName(item.PendingSource ?? "") : Path.GetFileName(item.Path);
        if (string.IsNullOrWhiteSpace(name)) name = "mídia";
        var text = (index + 1) + " · " + name;
        if (text.Length > 28) text = text[..27] + "…";
        var measured = g.MeasureString(text, _badgeFont);
        var x = Math.Clamp(box.X + 4, 3, Math.Max(3, bounds.Width - measured.Width - 8));
        var y = Math.Clamp(box.Y + 4, 3, Math.Max(3, bounds.Height - measured.Height - 4));
        var bg = new RectangleF(x - 3, y - 1, measured.Width + 6, measured.Height + 2);
        using var path = RoundedRect(bg, 4f);
        g.FillPath(_badgeBrush, path);
        g.DrawString(text, _badgeFont, _badgeText, x, y);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        var d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private Image? LoadVisual(MediaItem item)
    {
        var src = SourceResolver?.Invoke(item);
        if (string.IsNullOrWhiteSpace(src) || !File.Exists(src)) return null;
        if (_imageCache.TryGetValue(src, out var cached)) return cached;
        Image? loaded = null;
        try
        {
            var isVideo = ReactionTypes.IsVideoFile(src) ||
                          (!string.IsNullOrEmpty(item.Mime) && item.Mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase));
            if (isVideo)
            {
                // Real still frame of the video at its own aspect ratio.
                loaded = MediaThumbnail.TryGetFrame(src);
            }
            else
            {
                loaded = ImagePreview.TryLoad(src);
                // Image/GIF formats GDI+ cannot decode (e.g. WebP) still get a
                // real miniature from the Shell thumbnail provider when available.
                if (loaded is null) loaded = MediaThumbnail.TryGetFrame(src);
            }
        }
        catch
        {
            loaded = null;
        }
        _imageCache[src] = loaded;
        return loaded;
    }
}
