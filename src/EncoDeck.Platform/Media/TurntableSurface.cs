// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Platform.Media;

/// <summary>One transparent BGRA canvas shared by all the differently cropped angles of a WebP.</summary>
public sealed class TurntableSurface
{
    private readonly double _scale;

    public TurntableSurface(AnimatedWebp model, double scale)
    {
        _scale = scale;
        Width = ScaledSize(model.CanvasWidth, scale);
        Height = ScaledSize(model.CanvasHeight, scale);
        Pixels = new byte[checked(Width * Height * 4)];
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public static double DecodeScale(AnimatedWebp model, double width, double height, double raster)
    {
        // Leave headroom for sub-pixel placement and XAML downsampling on high-DPI displays.
        // Never enlarge the source or allocate an unbounded bitmap for a custom resource.
        double fit = Math.Min(width / model.CanvasWidth, height / model.CanvasHeight);
        double limit = Math.Min(1, 1536.0 / Math.Max(model.CanvasWidth, model.CanvasHeight));
        return Math.Min(limit, Math.Max(0.1, fit * raster * 1.5));
    }

    public static int ScaledSize(int size, double scale) => Math.Max(1, (int)Math.Round(size * scale));

    private (int X, int Y, int Width, int Height) Bounds(AnimatedWebpFrame frame)
    {
        int w = ScaledSize(frame.Width, _scale), h = ScaledSize(frame.Height, _scale);
        // Round the origin independently, keeping a crop which touches the edge inside the image.
        int x = Math.Min((int)Math.Round(frame.X * _scale), Width - w);
        int y = Math.Min((int)Math.Round(frame.Y * _scale), Height - h);
        return (x, y, w, h);
    }

    public bool Draw(AnimatedWebpFrame frame, ReadOnlySpan<byte> bgra) => Append(null, frame, bgra);

    /// <summary>Compose consecutive WebP patches in premultiplied BGRA. A null predecessor starts a new loop.</summary>
    public bool Append(AnimatedWebpFrame? previous, AnimatedWebpFrame frame, ReadOnlySpan<byte> bgra)
    {
        var (x, y, w, h) = Bounds(frame);
        if (x < 0 || y < 0 || bgra.Length != w * h * 4) return false;
        if (previous is null) Array.Clear(Pixels);
        else if (previous.DisposeToBackground)
        {
            var rect = Bounds(previous);
            for (int row = 0; row < rect.Height; row++)
                Pixels.AsSpan(((rect.Y + row) * Width + rect.X) * 4, rect.Width * 4).Clear();
        }
        for (int row = 0; row < h; row++)
        {
            var src = bgra.Slice(row * w * 4, w * 4);
            var dst = Pixels.AsSpan(((y + row) * Width + x) * 4, w * 4);
            if (!frame.Blend || previous is null) { src.CopyTo(dst); continue; }
            for (int i = 0; i < src.Length; i += 4)
            {
                int remaining = 255 - src[i + 3];
                for (int c = i; c < i + 4; c++)
                    dst[c] = (byte)(src[c] + (dst[c] * remaining + 127) / 255);
            }
        }
        return true;
    }
}
