using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ReactionManager;

/// <summary>
/// Real still frames for the placement stage (video/GIF/image miniature), with
/// the media's true aspect ratio. Videos (and images GDI+ cannot open, e.g.
/// WebP) use the Windows Shell thumbnail provider — the same frame Explorer
/// shows — so no external tools are needed. Returns null when the provider has
/// no thumbnail (the stage then falls back to the neutral placeholder).
/// </summary>
public static class MediaThumbnail
{
    // Square request: Shell thumbnails keep the source aspect ratio and fit inside it.
    public const int RequestSize = 512;
    // The stage box is small; cap the cached bitmap to keep memory low at high DPI.
    public const int MaxCachedDimension = 640;

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [Flags]
    private enum SIIGBF
    {
        RESIZETOFIT = 0x00,
        BIGGERSIZEOK = 0x01,
        THUMBNAILONLY = 0x08
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr hObject, int nCount, out BITMAP lpObject);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, byte[] lpvBits,
        ref BITMAPINFOHEADER lpbmi, uint usage);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr ho);

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    /// <summary>
    /// Returns a real frame/miniature of <paramref name="path"/> at its natural
    /// proportions (never stretched), already downscaled to
    /// <see cref="MaxCachedDimension"/>. Caller owns the returned bitmap.
    /// </summary>
    public static Image? TryGetFrame(string? path, int maxDimension = MaxCachedDimension)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string full;
        try
        {
            full = Path.GetFullPath(path);
            if (!File.Exists(full)) return null;
        }
        catch
        {
            return null;
        }

        IShellItemImageFactory? factory = null;
        var hbm = IntPtr.Zero;
        Bitmap? raw = null;
        try
        {
            SHCreateItemFromParsingName(full, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out factory);
            if (factory is null) return null;
            factory.GetImage(new SIZE { cx = RequestSize, cy = RequestSize },
                SIIGBF.THUMBNAILONLY | SIIGBF.BIGGERSIZEOK, out hbm);
            if (hbm == IntPtr.Zero) return null;
            raw = BitmapFromHBitmap(hbm);
            if (raw is null) return null;
            var capped = Math.Max(64, maxDimension);
            if (raw.Width <= capped && raw.Height <= capped)
            {
                var keep = raw;
                raw = null; // ownership moves to the caller
                return keep;
            }
            return Downscale(raw, capped);
        }
        catch
        {
            return null;
        }
        finally
        {
            raw?.Dispose();
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
            if (factory is not null) Marshal.ReleaseComObject(factory);
        }
    }

    private static Bitmap? BitmapFromHBitmap(IntPtr hbm)
    {
        if (GetObject(hbm, Marshal.SizeOf<BITMAP>(), out var bmp) == 0) return null;
        var w = bmp.bmWidth;
        var h = bmp.bmHeight;
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return null;

        var hdc = CreateCompatibleDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero) return null;
        try
        {
            var bi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down rows
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
                biSizeImage = (uint)(w * h * 4)
            };
            var pixels = new byte[w * h * 4];
            if (GetDIBits(hdc, hbm, 0, (uint)h, pixels, ref bi, 0) == 0) return null;

            // Providers with no alpha channel hand back 32bpp bits with A=0;
            // treat that as fully opaque instead of an invisible bitmap.
            var hasAlpha = false;
            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0) { hasAlpha = true; break; }
            }
            if (!hasAlpha)
            {
                for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            }

            var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var stride = w * 4;
                for (var y = 0; y < h; y++)
                    Marshal.Copy(pixels, y * stride, data.Scan0 + y * data.Stride, stride);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return bitmap;
        }
        finally
        {
            DeleteDC(hdc);
        }
    }

    private static Bitmap Downscale(Bitmap source, int maxDimension)
    {
        var scale = maxDimension / (double)Math.Max(source.Width, source.Height);
        var w = Math.Max(1, (int)Math.Round(source.Width * scale));
        var h = Math.Max(1, (int)Math.Round(source.Height * scale));
        var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(result);
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            using var attr = new ImageAttributes();
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attr);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}
