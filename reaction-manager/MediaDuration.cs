using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ReactionManager;

/// <summary>Full lengths read from the media files themselves (no external tools).</summary>
public sealed record MediaLengths(long? ContainerMs, long? VideoMs, long? AudioMs);

public static class MediaDuration
{
    public static string FormatSeconds(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "—";
        return seconds.ToString("0.##", new CultureInfo("pt-BR")) + " s";
    }

    public static string FormatMilliseconds(long milliseconds) => FormatSeconds(milliseconds / 1000.0);

    /// <summary>Full audio length of an MP3 file, or of a video's own audio track.</summary>
    public static long? TryGetAudioDurationMs(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            if (ext == ".mp3") return ReadMp3Ms(path);
            return Read(path).AudioMs;
        }
        catch { return null; }
    }

    /// <summary>Full video length of an MP4/MOV/M4V/WebM file.</summary>
    public static long? TryGetVideoDurationMs(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".mp3") return null;
        try { return Read(path).VideoMs; }
        catch { return null; }
    }

    public static MediaLengths Read(string? path)
    {
        var none = new MediaLengths(null, null, null);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return none;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            if (ext == ".mp3")
            {
                var ms = ReadMp3Ms(path);
                return new MediaLengths(ms, null, ms);
            }
            if (ext is ".mp4" or ".m4v" or ".mov") return ReadIsoBmff(path);
            if (ext == ".webm") return ReadWebm(path);
        }
        catch { }
        return none;
    }

    // ------------------------------------------------------------------- MP3
    private static int Mp3BitrateKbps(int versionBits, int layerBits, int index)
    {
        // versionBits: 0 = MPEG 2.5, 2 = MPEG 2, 3 = MPEG 1.
        // layerBits: 3 = Layer I, 2 = Layer II, 1 = Layer III.
        int[]? table = (versionBits, layerBits) switch
        {
            (3, 3) => new[] { 0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0 },
            (3, 2) => new[] { 0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0 },
            (3, 1) => new[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 },
            (_, 3) => new[] { 0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, 0 },
            (_, 2) => new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 },
            (_, 1) => new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 },
            _ => null
        };
        return table is null ? 0 : table[index];
    }

    private static bool TryParseMp3Frame(byte[] data, int pos, int end, out int frameLen, out int samples, out int sampleRate)
    {
        frameLen = 0; samples = 0; sampleRate = 0;
        if (pos < 0 || pos + 4 > end) return false;
        if (data[pos] != 0xFF || (data[pos + 1] & 0xE0) != 0xE0) return false;
        var b1 = data[pos + 1];
        var b2 = data[pos + 2];
        var versionBits = (b1 >> 3) & 0x03;
        var layerBits = (b1 >> 1) & 0x03;
        if (versionBits == 1 || layerBits == 0) return false;
        var bitrateIndex = (b2 >> 4) & 0x0F;
        var sampleRateIndex = (b2 >> 2) & 0x03;
        if (bitrateIndex == 0 || bitrateIndex == 15 || sampleRateIndex == 3) return false;
        var padding = (b2 >> 1) & 0x01;
        var bitrate = Mp3BitrateKbps(versionBits, layerBits, bitrateIndex);
        if (bitrate <= 0) return false;
        sampleRate = versionBits switch
        {
            3 => sampleRateIndex switch { 0 => 44100, 1 => 48000, _ => 32000 },
            2 => sampleRateIndex switch { 0 => 22050, 1 => 24000, _ => 16000 },
            _ => sampleRateIndex switch { 0 => 11025, 1 => 12000, _ => 8000 }
        };
        var kbps = bitrate * 1000;
        if (layerBits == 3) // Layer I
        {
            frameLen = ((12 * kbps / sampleRate) + padding) * 4;
            samples = 384;
        }
        else if (layerBits == 2) // Layer II
        {
            frameLen = (144 * kbps / sampleRate) + padding;
            samples = 1152;
        }
        else // Layer III
        {
            var factor = versionBits == 3 ? 144 : 72;
            frameLen = (factor * kbps / sampleRate) + padding;
            samples = versionBits == 3 ? 1152 : 576;
        }
        return frameLen >= 4;
    }

    private static long? ReadMp3Ms(string path)
    {
        var data = File.ReadAllBytes(path);
        var end = data.Length;
        if (end < 4) return null;
        var pos = 0;
        // ID3v2 tag at the start.
        if (end >= 10 && data[0] == (byte)'I' && data[1] == (byte)'D' && data[2] == (byte)'3')
        {
            var size = ((data[6] & 0x7F) << 21) | ((data[7] & 0x7F) << 14) |
                       ((data[8] & 0x7F) << 7) | (data[9] & 0x7F);
            pos = 10 + size;
            if ((data[5] & 0x10) != 0) pos += 10; // footer
            if (pos < 0 || pos >= end) return null;
        }
        // ID3v1 tag at the end.
        if (end - pos >= 128 && data[end - 128] == (byte)'T' && data[end - 127] == (byte)'A' && data[end - 126] == (byte)'G')
            end -= 128;

        double durationSec = 0;
        var frames = 0;
        while (pos + 4 <= end)
        {
            if (!TryParseMp3Frame(data, pos, end, out var frameLen, out var samples, out var sampleRate))
            {
                pos++;
                continue;
            }
            // A real frame is followed by another valid frame header (or the end of audio).
            if (pos + frameLen + 4 <= end &&
                !TryParseMp3Frame(data, pos + frameLen, end, out _, out _, out _))
            {
                pos++;
                continue;
            }
            durationSec += (double)samples / sampleRate;
            frames++;
            pos += frameLen;
        }
        if (frames == 0 || durationSec <= 0) return null;
        return (long)Math.Round(durationSec * 1000.0);
    }

    // --------------------------------------------------------------- MP4/MOV
    private static byte[] ReadAt(Stream s, long pos, int count)
    {
        if (count <= 0 || pos < 0 || pos >= s.Length) return Array.Empty<byte>();
        s.Position = pos;
        var buf = new byte[count];
        var read = 0;
        while (read < count)
        {
            var n = s.Read(buf, read, count - read);
            if (n <= 0) break;
            read += n;
        }
        return read == count ? buf : buf[..read];
    }

    private static bool TryReadBoxHeader(Stream s, long pos, long limit, out string type, out long dataStart, out long end)
    {
        type = ""; dataStart = 0; end = 0;
        if (pos < 0 || pos + 8 > limit) return false;
        var head = ReadAt(s, pos, 8);
        if (head.Length < 8) return false;
        ulong size = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(0, 4));
        type = Encoding.ASCII.GetString(head, 4, 4);
        long header = 8;
        if (size == 1)
        {
            var big = ReadAt(s, pos + 8, 8);
            if (big.Length < 8) return false;
            size = BinaryPrimitives.ReadUInt64BigEndian(big);
            header = 16;
        }
        else if (size == 0)
        {
            size = (ulong)(limit - pos);
        }
        if (size < (ulong)header) return false;
        var remaining = (ulong)(limit - pos);
        end = size > remaining ? limit : pos + (long)size;
        dataStart = pos + header;
        return end >= dataStart;
    }

    private static IEnumerable<(string Type, long DataStart, long End)> ChildBoxes(Stream s, long start, long end)
    {
        var pos = start;
        while (pos + 8 <= end)
        {
            if (!TryReadBoxHeader(s, pos, end, out var type, out var dataStart, out var boxEnd)) yield break;
            yield return (type, dataStart, boxEnd);
            if (boxEnd <= pos) yield break;
            pos = boxEnd;
        }
    }

    private static long? MsFromTime(ulong units, uint timescale)
    {
        if (timescale == 0 || units == 0 || units == ulong.MaxValue) return null;
        var ms = units * 1000.0 / timescale;
        if (ms <= 0 || ms > 365.0 * 24 * 3600 * 1000) return null;
        return (long)Math.Round(ms);
    }

    private static long? ReadMvhdMs(Stream s, long start, long end)
    {
        var buf = ReadAt(s, start, (int)Math.Min(32, end - start));
        if (buf.Length < 20) return null;
        if (buf[0] == 1)
        {
            if (buf.Length < 32) return null;
            var timescale = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(20, 4));
            var duration = BinaryPrimitives.ReadUInt64BigEndian(buf.AsSpan(24, 8));
            return MsFromTime(duration, timescale);
        }
        else
        {
            var timescale = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(12, 4));
            var duration = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(16, 4));
            return MsFromTime(duration, timescale);
        }
    }

    private static long? ReadMdhdMs(Stream s, long start, long end)
    {
        var buf = ReadAt(s, start, (int)Math.Min(32, end - start));
        if (buf.Length < 20) return null;
        if (buf[0] == 1)
        {
            if (buf.Length < 32) return null;
            var timescale = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(20, 4));
            var duration = BinaryPrimitives.ReadUInt64BigEndian(buf.AsSpan(24, 8));
            return MsFromTime(duration, timescale);
        }
        else
        {
            var timescale = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(12, 4));
            var duration = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(16, 4));
            return MsFromTime(duration, timescale);
        }
    }

    private static string ReadHandlerType(Stream s, long start, long end)
    {
        var buf = ReadAt(s, start, (int)Math.Min(12, end - start));
        return buf.Length < 12 ? "" : Encoding.ASCII.GetString(buf, 8, 4);
    }

    private static (string Handler, long? DurationMs) ReadTrak(Stream s, long start, long end)
    {
        var handler = "";
        long? duration = null;
        foreach (var child in ChildBoxes(s, start, end))
        {
            if (child.Type != "mdia") continue;
            foreach (var inner in ChildBoxes(s, child.DataStart, child.End))
            {
                if (inner.Type == "mdhd") duration = ReadMdhdMs(s, inner.DataStart, inner.End);
                else if (inner.Type == "hdlr") handler = ReadHandlerType(s, inner.DataStart, inner.End);
            }
        }
        return (handler, duration);
    }

    private static MediaLengths ReadIsoBmff(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var len = fs.Length;
        foreach (var box in ChildBoxes(fs, 0, len))
        {
            if (box.Type != "moov") continue;
            long? containerMs = null, videoMs = null, audioMs = null;
            bool hasVideo = false, hasAudio = false;
            foreach (var child in ChildBoxes(fs, box.DataStart, box.End))
            {
                if (child.Type == "mvhd")
                {
                    containerMs = ReadMvhdMs(fs, child.DataStart, child.End);
                }
                else if (child.Type == "trak")
                {
                    var (handler, trackMs) = ReadTrak(fs, child.DataStart, child.End);
                    if (handler == "vide") { hasVideo = true; if (trackMs is not null) videoMs = trackMs; }
                    else if (handler == "soun") { hasAudio = true; if (trackMs is not null) audioMs = trackMs; }
                }
            }
            return new MediaLengths(
                containerMs,
                videoMs ?? (hasVideo ? containerMs : null),
                audioMs ?? (hasAudio ? containerMs : null));
        }
        return new MediaLengths(null, null, null);
    }

    // ----------------------------------------------------------------- WebM
    private static bool TryReadEbmlHeader(Stream s, long pos, long limit, bool isId, out uint value, out int length, out bool unknown)
    {
        value = 0; length = 0; unknown = false;
        if (pos < 0 || pos >= limit) return false;
        var first = ReadAt(s, pos, 1);
        if (first.Length < 1 || first[0] == 0) return false;
        var b0 = first[0];
        var len = 1;
        byte mask = 0x80;
        while (len <= 8 && (b0 & mask) == 0) { len++; mask >>= 1; }
        if (len > 8 || pos + len > limit) return false;
        if (isId && len > 4) return false;
        var buf = ReadAt(s, pos, len);
        if (buf.Length < len) return false;
        if (isId)
        {
            ulong idv = 0;
            for (var i = 0; i < len; i++) idv = (idv << 8) | buf[i];
            value = (uint)idv;
        }
        else
        {
            ulong v = (ulong)(buf[0] & (mask - 1));
            for (var i = 1; i < len; i++) v = (v << 8) | buf[i];
            unknown = v == ((1UL << (7 * len)) - 1);
            value = (uint)v;
        }
        length = len;
        return true;
    }

    private static ulong ReadUIntBe(Stream s, long pos, int count)
    {
        var buf = ReadAt(s, pos, count);
        ulong v = 0;
        foreach (var b in buf) v = (v << 8) | b;
        return v;
    }

    private static double? ParseWebmInfo(Stream s, long start, long end)
    {
        ulong timecodeScale = 1_000_000;
        double? duration = null;
        var pos = start;
        while (pos + 2 <= end)
        {
            if (!TryReadEbmlHeader(s, pos, end, true, out var id, out var idLen, out _)) break;
            if (!TryReadEbmlHeader(s, pos + idLen, end, false, out var size, out var sizeLen, out var unknown)) break;
            var dataStart = pos + idLen + sizeLen;
            var elemEnd = unknown ? end : Math.Min(end, dataStart + (long)size);
            var n = elemEnd - dataStart;
            if (id == 0x2AD7B1 && n >= 1 && n <= 8)
            {
                timecodeScale = ReadUIntBe(s, dataStart, (int)n);
            }
            else if (id == 0x4489 && n == 4)
            {
                var b = ReadAt(s, dataStart, 4);
                if (b.Length == 4) duration = BinaryPrimitives.ReadSingleBigEndian(b);
            }
            else if (id == 0x4489 && n == 8)
            {
                var b = ReadAt(s, dataStart, 8);
                if (b.Length == 8) duration = BinaryPrimitives.ReadDoubleBigEndian(b);
            }
            if (elemEnd <= pos) break;
            pos = elemEnd;
        }
        if (duration is null || double.IsNaN(duration.Value) || duration.Value <= 0) return null;
        return duration.Value * timecodeScale / 1_000_000.0;
    }

    private static void ParseWebmTracks(Stream s, long start, long end, ref bool hasVideo, ref bool hasAudio)
    {
        var pos = start;
        while (pos + 2 <= end)
        {
            if (!TryReadEbmlHeader(s, pos, end, true, out var id, out var idLen, out _)) break;
            if (!TryReadEbmlHeader(s, pos + idLen, end, false, out var size, out var sizeLen, out var unknown)) break;
            var dataStart = pos + idLen + sizeLen;
            var elemEnd = unknown ? end : Math.Min(end, dataStart + (long)size);
            if (id == 0xAE) // TrackEntry
            {
                var trackType = 0UL;
                var tpos = dataStart;
                while (tpos + 2 <= elemEnd)
                {
                    if (!TryReadEbmlHeader(s, tpos, elemEnd, true, out var cid, out var cidLen, out _)) break;
                    if (!TryReadEbmlHeader(s, tpos + cidLen, elemEnd, false, out var csize, out var csizeLen, out var cunknown)) break;
                    var cdata = tpos + cidLen + csizeLen;
                    var cend = cunknown ? elemEnd : Math.Min(elemEnd, cdata + (long)csize);
                    if (cid == 0x83 && cend - cdata is >= 1 and <= 8) trackType = ReadUIntBe(s, cdata, (int)(cend - cdata));
                    if (cend <= tpos) break;
                    tpos = cend;
                }
                if (trackType == 1) hasVideo = true;
                else if (trackType == 2) hasAudio = true;
            }
            if (elemEnd <= pos) break;
            pos = elemEnd;
        }
    }

    private static MediaLengths ReadWebm(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var len = fs.Length;
        long pos = 0;
        long segmentStart = -1, segmentEnd = len;
        while (pos + 2 <= len)
        {
            if (!TryReadEbmlHeader(fs, pos, len, true, out var id, out var idLen, out _)) break;
            if (!TryReadEbmlHeader(fs, pos + idLen, len, false, out var size, out var sizeLen, out var unknown)) break;
            var dataStart = pos + idLen + sizeLen;
            var elemEnd = unknown ? len : Math.Min(len, dataStart + (long)size);
            if (id == 0x1A45DFA3) { pos = elemEnd; continue; } // EBML header
            if (id == 0x18538067) { segmentStart = dataStart; segmentEnd = elemEnd; break; } // Segment
            if (elemEnd <= pos) break;
            pos = elemEnd;
        }
        if (segmentStart < 0) return new MediaLengths(null, null, null);

        double? durationMs = null;
        bool hasVideoTrack = false, hasAudioTrack = false;
        pos = segmentStart;
        while (pos + 2 <= segmentEnd)
        {
            if (!TryReadEbmlHeader(fs, pos, segmentEnd, true, out var id, out var idLen, out _)) break;
            if (!TryReadEbmlHeader(fs, pos + idLen, segmentEnd, false, out var size, out var sizeLen, out var unknown)) break;
            var dataStart = pos + idLen + sizeLen;
            var elemEnd = unknown ? segmentEnd : Math.Min(segmentEnd, dataStart + (long)size);
            if (id == 0x1549A966) durationMs = ParseWebmInfo(fs, dataStart, elemEnd);
            else if (id == 0x1654AE6B) ParseWebmTracks(fs, dataStart, elemEnd, ref hasVideoTrack, ref hasAudioTrack);
            else if (id == 0x1F43B675) break; // first Cluster: Info/Tracks are already behind us
            if (elemEnd <= pos) break;
            pos = elemEnd;
        }
        long? container = durationMs.HasValue ? (long)Math.Round(durationMs.Value) : null;
        return new MediaLengths(container, container, hasAudioTrack ? container : null);
    }
}
