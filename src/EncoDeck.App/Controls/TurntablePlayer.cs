// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Platform.Media;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics.DirectX;

namespace EncoDeck.App.Controls;

/// <summary>
/// A home turntable plays on Win2D's draw thread. A title-bar press can block the XAML
/// dispatcher until Windows decides whether to move the window. No frame needs that dispatcher.
/// </summary>
internal sealed class TurntablePlayer : IDisposable
{
    private readonly object _drawLock = new();
    private readonly TurntableMotion _motion;
    private readonly AnimatedWebp _model;
    private readonly Func<int, byte[]?> _request;
    private volatile TurntableSurface? _surface;
    private CanvasBitmap? _bitmap;
    private int _frame = -1;
    private int _presented;

    public CanvasAnimatedControl Control { get; } = new()
    {
        ClearColor = Microsoft.UI.Colors.Transparent,
        IsHitTestVisible = false,
        IsFixedTimeStep = false,
        Paused = true,
    };

    public bool IsPlaying => _surface is not null;
    public int Presented => Volatile.Read(ref _presented);
    public int Frame => Volatile.Read(ref _frame);

    public TurntablePlayer(TurntableMotion motion, AnimatedWebp model, Func<int, byte[]?> request)
    {
        _motion = motion;
        _model = model;
        _request = request;
        Control.Draw += Draw;
    }

    // Keep a single Win2D control for this model. Removing and immediately reattaching
    // controls during layout can leave native resize work queued for an unloaded canvas.
    public void Start(TurntableSurface surface)
    {
        SetSurface(surface);
        Control.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        Control.Paused = false;
    }

    public void Pause()
    {
        Control.Paused = true;
        SetSurface(null);
        Control.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    public void SetSurface(TurntableSurface? surface)
    {
        // Return ownership of the previous canvas and motion before the UI reuses them.
        lock (_drawLock)
        {
            _surface = surface;
            _bitmap?.Dispose();
            _bitmap = null;
            _frame = -1;
        }
    }

    private void Draw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        var drawing = args.DrawingSession;
        var size = sender.Size;
        lock (_drawLock)
        {
            if (_surface is not { } surface) return;
            if (_bitmap is not null && _bitmap.Device != drawing.Device)
            {
                _bitmap.Dispose();
                _bitmap = null;
                _frame = -1;
            }
            _motion.Advance(args.Timing.ElapsedTime.TotalSeconds);
            int frame = _motion.Frame;
            if (frame != _frame && _request(frame) is { } pixels && surface.Draw(_model.Frames[frame], pixels))
            {
                if (_bitmap is null)
                    _bitmap = CanvasBitmap.CreateFromBytes(sender, surface.Pixels, surface.Width, surface.Height,
                        DirectXPixelFormat.B8G8R8A8UIntNormalized);
                else
                    _bitmap.SetPixelBytes(surface.Pixels);
                _frame = frame;
                Interlocked.Increment(ref _presented);
            }
            // Keep drawing the previous angle if the next one is still decoding.
            if (_bitmap is null) return;
            double fit = Math.Min(size.Width / _model.CanvasWidth, size.Height / _model.CanvasHeight);
            double width = fit * _model.CanvasWidth, height = fit * _model.CanvasHeight;
            drawing.DrawImage(_bitmap, new Rect((size.Width - width) / 2, (size.Height - height) / 2, width, height));
        }
    }

    public void Dispose()
    {
        if (IsPlaying) Pause();
        Control.Draw -= Draw;
        Control.RemoveFromVisualTree();
    }
}
