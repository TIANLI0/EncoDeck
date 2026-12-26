// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Serialization;
using EncoDeck.Core.Resources;

namespace EncoDeck.Platform.Resources;

/// <summary>A crop in image coordinates. Offsets are fractions of the available travel on each axis.</summary>
public sealed record ArtworkFrame(int Width, int Height, bool Fill = true, double Zoom = 1,
    double X = 0, double Y = 0, int Turns = 0, bool ShowTitle = true, bool ShowBattery = true, bool ShowIcon = false)
{
    public static bool IsPopup(DeviceResourceRole role) =>
        role is DeviceResourceRole.PopupAnimation or DeviceResourceRole.PopupAnimationDark;

    public static (double Width, double Height) Viewport(DeviceResourceRole role) => role switch
    {
        DeviceResourceRole.PopupAnimation or DeviceResourceRole.PopupAnimationDark => (PopupLayout.Width, PopupLayout.Height),
        // Home sizes its illustration responsively. Use a landscape crop, then fit it at any window size.
        DeviceResourceRole.Device or DeviceResourceRole.DeviceAnimation or DeviceResourceRole.DeviceAnimationDark => (320, 240),
        _ => (72, 64),
    };

    internal bool Valid => Width > 0 && Height > 0 && (long)Width * Height <= 16_777_216
        && Zoom is >= 1 and <= 4 && X is >= -1 and <= 1 && Y is >= -1 and <= 1 && Turns is >= 0 and <= 3;

    public ArtworkFrame Rotate() => this with { Turns = (Turns + 1) % 4, X = -Y, Y = X };

    public ArtworkFrame Move(double dx, double dy, double width, double height)
    {
        var layout = Place(width, height);
        static double Shift(double value, double delta, double travel) =>
            travel < 0.01 ? 0 : Math.Clamp(value + delta / travel, -1, 1);
        return this with { X = Shift(X, dx, layout.TravelX), Y = Shift(Y, dy, layout.TravelY) };
    }

    public (double Scale, double TravelX, double TravelY) Place(double width, double height)
    {
        var (w, h) = Turns % 2 == 0 ? (Width, Height) : (Height, Width);
        double scale = Fill ? Math.Max(width / w, height / h) * Zoom : Math.Min(width / w, height / h);
        return (scale, Math.Max(0, (w * scale - width) / 2), Math.Max(0, (h * scale - height) / 2));
    }

    // Home images also appear in other controls, so export the chosen rectangle once. Popup themes
    // keep the framing alongside the media for lossless re-editing and to preserve animation.
    internal (uint X, uint Y, uint Width, uint Height) Crop(DeviceResourceRole role)
    {
        var (width, height) = Viewport(role);
        var (scale, dx, dy) = Place(width, height);
        var (w, h) = Turns % 2 == 0 ? (Width, Height) : (Height, Width);
        int cw = Math.Clamp((int)Math.Round(width / scale), 1, w);
        int ch = Math.Clamp((int)Math.Round(height / scale), 1, h);
        int x = Math.Clamp((int)Math.Round(dx * (1 - X) / scale), 0, w - cw);
        int y = Math.Clamp((int)Math.Round(dy * (1 - Y) / scale), 0, h - ch);
        return ((uint)x, (uint)y, (uint)cw, (uint)ch);
    }

    internal Task WriteAsync(string folder, CancellationToken ct) => File.WriteAllTextAsync(Path.Combine(folder, "frame.json"),
        JsonSerializer.Serialize(this, ArtworkJsonContext.Default.ArtworkFrame), ct);

    public static ArtworkFrame? Read(string media)
    {
        string path = Path.Combine(Path.GetDirectoryName(media)!, "frame.json");
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: > 0 and <= 1024 }) return null;
            var frame = JsonSerializer.Deserialize(File.ReadAllText(path), ArtworkJsonContext.Default.ArtworkFrame);
            return frame is { Valid: true } ? frame : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

[JsonSerializable(typeof(ArtworkFrame))]
internal sealed partial class ArtworkJsonContext : JsonSerializerContext;
