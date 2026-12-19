// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Platform.Media;

/// <summary>Looping WebP playback or manual rotation. Input never interrupts playback.</summary>
public sealed class TurntableMotion(IReadOnlyList<int> durations)
{
    private readonly double[] _seconds = durations.Select(ms => Math.Clamp(ms, 10, 10_000) / 1000.0).ToArray();
    private double _position;
    private double _anchor;
    private double _target;
    private bool _autoPlay = true;

    public bool AutoPlay
    {
        get => _autoPlay;
        set
        {
            if (value == _autoPlay) return;
            _autoPlay = value;
            IsDragging = false;
            _position = _anchor = _target = Wrap(_position);
        }
    }

    public bool IsDragging { get; private set; }
    public bool IsMoving => AutoPlay || IsDragging || _position != _target;
    public int Frame => _seconds.Length == 0 ? 0 : (int)Wrap(_position);

    private double Wrap(double position) => _seconds.Length == 0 ? 0 : (position % _seconds.Length + _seconds.Length) % _seconds.Length;

    public void BeginDrag()
    {
        if (AutoPlay) return;
        IsDragging = true;
        _position = _anchor = _target = Wrap(_position);
    }

    public void DragTo(double distance, double width, bool animate = true)
    {
        if (!IsDragging || !double.IsFinite(distance) || !double.IsFinite(width)) return;
        _target = _anchor + distance * _seconds.Length / Math.Max(1, width * 1.6);
        if (!animate) _position = _target;
    }

    public void EndDrag() => IsDragging = false;

    public void Step(int frames)
    {
        if (AutoPlay || IsDragging) return;
        _position = _target = Wrap(_position + frames);
    }

    public void Advance(double elapsedSeconds)
    {
        if (_seconds.Length == 0 || !double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return;
        double dt = Math.Min(elapsedSeconds, 0.1); // Do not catch up after suspension or a blocked UI thread.
        if (!AutoPlay)
        {
            // Keep the model close to the pointer even when a drag spans hundreds of frames.
            _position += (_target - _position) * (1 - Math.Exp(-(IsDragging ? 22 : 12) * dt));
            if (Math.Abs(_target - _position) < 0.01) _position = _target;
            return;
        }
        _position = Wrap(_position);
        while (dt > 0)
        {
            int index = Frame;
            double remainder = (1 - (_position - Math.Floor(_position))) * _seconds[index];
            if (dt < remainder) { _position += dt / _seconds[index]; break; }
            dt -= remainder;
            _position = Wrap(Math.Floor(_position) + 1);
        }
    }
}
