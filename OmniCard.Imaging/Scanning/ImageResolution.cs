using System.Buffers.Binary;
using BitMiracle.LibTiff.Classic;

namespace OmniCard.Imaging.Scanning;

/// <summary>Reads the resolution an image file records (PNG <c>pHYs</c>, JPEG JFIF / EXIF, TIFF tags), in
/// dots per inch. Null when the file doesn't say, or says something implausible for a scan.</summary>
public static class ImageResolution
{
    private const double MinDpi = 50, MaxDpi = 4800;

    public static (double X, double Y)? Read(byte[] data)
    {
        try
        {
            var dpi = data.Length switch
            {
                > 8 when data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G' => ReadPng(data),
                > 4 when data[0] == 0xFF && data[1] == 0xD8 => ReadJpeg(data),
                > 4 when (data[0] == 'I' && data[1] == 'I') || (data[0] == 'M' && data[1] == 'M') => ReadTiff(data),
                _ => null,
            };
            return dpi is { } d && Plausible(d.X) && Plausible(d.Y) ? d : null;
        }
        catch (Exception)
        {
            return null; // a malformed header just means "unknown"
        }
    }

    private static bool Plausible(double dpi) => dpi is >= MinDpi and <= MaxDpi;

    // pHYs: pixels per unit X/Y (uint32 BE) + unit (1 = metre).
    private static (double X, double Y)? ReadPng(byte[] d)
    {
        int i = 8;
        while (i + 12 <= d.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(i));
            var type = d.AsSpan(i + 4, 4);
            if (type.SequenceEqual("pHYs"u8) && len >= 9 && i + 8 + 9 <= d.Length)
            {
                uint x = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(i + 8));
                uint y = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(i + 12));
                return d[i + 16] == 1 ? (x * 0.0254, y * 0.0254) : null;
            }
            if (type.SequenceEqual("IDAT"u8) || len < 0) return null; // pHYs must precede the image data
            i += 12 + len;
        }
        return null;
    }

    // JFIF APP0 density (units 1 = dpi, 2 = dots/cm); otherwise the EXIF APP1 X/YResolution.
    private static (double X, double Y)? ReadJpeg(byte[] d)
    {
        int i = 2;
        while (i + 4 <= d.Length && d[i] == 0xFF)
        {
            byte marker = d[i + 1];
            if (marker is 0xD9 or 0xDA) break; // end of image / start of scan
            int len = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(i + 2));
            int seg = i + 4;
            if (marker == 0xE0 && len >= 14 && d.AsSpan(seg, 5).SequenceEqual("JFIF\0"u8))
            {
                byte units = d[seg + 7];
                int x = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(seg + 8));
                int y = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(seg + 10));
                if (units == 1) return (x, y);
                if (units == 2) return (x * 2.54, y * 2.54);
            }
            else if (marker == 0xE1 && len >= 8 && d.AsSpan(seg, 6).SequenceEqual("Exif\0\0"u8))
            {
                if (ReadExifTiffHeader(d.AsSpan(seg + 6, len - 8)) is { } exif) return exif;
            }
            i += 2 + len;
        }
        return null;
    }

    // Minimal TIFF-structure walk of IFD0 for XResolution (282), YResolution (283), ResolutionUnit (296).
    private static (double X, double Y)? ReadExifTiffHeader(ReadOnlySpan<byte> t)
    {
        if (t.Length < 8) return null;
        bool le = t[0] == 'I';
        uint U32(ReadOnlySpan<byte> s) => le ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        ushort U16(ReadOnlySpan<byte> s) => le ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        int ifd = (int)U32(t[4..]);
        if (ifd < 8 || ifd + 2 > t.Length) return null;
        int n = U16(t[ifd..]);
        double? x = null, y = null; int unit = 2;
        for (int k = 0; k < n; k++)
        {
            int e = ifd + 2 + k * 12;
            if (e + 12 > t.Length) break;
            ushort tag = U16(t[e..]);
            if (tag is 282 or 283)
            {
                int off = (int)U32(t[(e + 8)..]);
                if (off + 8 > t.Length) continue;
                uint num = U32(t[off..]), den = U32(t[(off + 4)..]);
                if (den == 0) continue;
                if (tag == 282) x = (double)num / den; else y = (double)num / den;
            }
            else if (tag == 296) unit = U16(t[(e + 8)..]);
        }
        if (x is not { } xv || y is not { } yv) return null;
        return unit switch { 2 => (xv, yv), 3 => (xv * 2.54, yv * 2.54), _ => null };
    }

    private static (double X, double Y)? ReadTiff(byte[] d)
    {
        using var tiff = Tiff.ClientOpen("image", "r", new MemoryStream(d), new TiffStream());
        if (tiff is null) return null;
        var xf = tiff.GetField(TiffTag.XRESOLUTION);
        var yf = tiff.GetField(TiffTag.YRESOLUTION);
        if (xf is null || yf is null) return null;
        double x = xf[0].ToDouble(), y = yf[0].ToDouble();
        var unitField = tiff.GetField(TiffTag.RESOLUTIONUNIT);
        var unit = unitField is null ? ResUnit.INCH : (ResUnit)unitField[0].ToInt();
        return unit switch
        {
            ResUnit.INCH => (x, y),
            ResUnit.CENTIMETER => (x * 2.54, y * 2.54),
            _ => null,
        };
    }
}
