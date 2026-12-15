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

    public bool Draw(AnimatedWebpFrame frame, ReadOnlySpan<byte> bgra)
    {
        int w = ScaledSize(frame.Width, _scale), h = ScaledSize(frame.Height, _scale);
        if (w > Width || h > Height || bgra.Length != w * h * 4) return false;
        // Round the origin independently, keeping a crop which touches the edge inside the image.
        int x = Math.Min((int)Math.Round(frame.X * _scale), Width - w);
        int y = Math.Min((int)Math.Round(frame.Y * _scale), Height - h);
        Array.Clear(Pixels);
        for (int row = 0; row < h; row++)
            bgra.Slice(row * w * 4, w * 4).CopyTo(Pixels.AsSpan(((y + row) * Width + x) * 4));
        return true;
    }
}
