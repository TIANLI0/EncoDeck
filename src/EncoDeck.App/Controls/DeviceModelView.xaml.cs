// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using EncoDeck.App.Services;
using EncoDeck.Core.Configuration;
using EncoDeck.Platform.Media;
using EncoDeck.Platform.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace EncoDeck.App.Controls;

/// <summary>
/// HeyMelody's 3D device model. Either a 360° turntable stored as an animated WebP whose frames are
/// evenly spaced viewing angles — continuous playback or manual drag and arrow keys, according
/// to the user's motion preference. Each angle is decoded at display
/// resolution, with a small cache — or a real 3D scene (<c>.vfxms</c>), shown by
/// <see cref="DeviceSceneView"/>. Without a model, or until the scene is ready, it shows the still
/// product image.
/// </summary>
public sealed partial class DeviceModelView : UserControl
{
    public static readonly DependencyProperty IsHeadphonesProperty = DependencyProperty.Register(
        nameof(IsHeadphones), typeof(bool), typeof(DeviceModelView), new PropertyMetadata(false, (d, e) => ((DeviceModelView)d).Still.IsHeadphones = (bool)e.NewValue));

    /// <summary>Selects the headphones illustration when no product image is available.</summary>
    public bool IsHeadphones
    {
        get => (bool)GetValue(IsHeadphonesProperty);
        set => SetValue(IsHeadphonesProperty, value);
    }

    public static readonly DependencyProperty ModelPathProperty = DependencyProperty.Register(
        nameof(ModelPath), typeof(string), typeof(DeviceModelView), new PropertyMetadata(null, (d, _) => ((DeviceModelView)d).OnModelPathChanged()));

    public static readonly DependencyProperty ImagePathProperty = DependencyProperty.Register(
        nameof(ImagePath), typeof(string), typeof(DeviceModelView), new PropertyMetadata(null, (d, _) => ((DeviceModelView)d).Still.SourcePath = ((DeviceModelView)d).ImagePath));

    // The animated control's swap chain composites directly over Mica. Match the navigation
    // content layer under the rest of the page, including when its theme changes.
    public static readonly DependencyProperty PlaybackBackgroundProperty = DependencyProperty.Register(
        nameof(PlaybackBackground), typeof(SolidColorBrush), typeof(DeviceModelView),
        new PropertyMetadata(null, (d, _) => ((DeviceModelView)d).UpdatePlaybackBackground()));

    public SolidColorBrush? PlaybackBackground
    {
        get => (SolidColorBrush?)GetValue(PlaybackBackgroundProperty);
        set => SetValue(PlaybackBackgroundProperty, value);
    }

    private void UpdatePlaybackBackground()
    {
        if (_player is not null) _player.Control.ClearColor = PlaybackBackground?.Color ?? Microsoft.UI.Colors.Transparent;
    }

    /// <summary>Frames kept when not every angle fits <see cref="KeepAllBudgetBytes"/>.</summary>
    private const int CacheCapacity = 24;
    /// <summary>How many frames ahead of playback are decoded in advance.</summary>
    private const int PrefetchFrames = 12;
    /// <summary>Decoded pixels kept for a whole turn at most (e.g. 180 angles of about 420 x 420).</summary>
    private const long KeepAllBudgetBytes = 128L * 1024 * 1024;

    /// <summary>Decoded BGRA pixels per angle (shared with the background decoder; lock on it).</summary>
    private readonly Dictionary<int, byte[]> _cache = [];
    private readonly HashSet<int> _failed = [];
    private readonly LinkedList<int> _recent = new();
    private readonly SemaphoreSlim _decoderWake = new(0);
    private readonly DispatcherQueue _ui;
    private CancellationTokenSource? _decoderCancel;
    private WriteableBitmap? _surface;
    private TurntableSurface? _canvas;
    private bool _keepAll;
    private int _windowCapacity = CacheCapacity;
    /// <summary>Direction of travel (+1 / -1), so prefetching follows a drag backwards too.</summary>
    private int _direction = 1;
    private AnimatedWebp? _model;
    /// <summary>The model path being loaded or shown; a newer request supersedes an older load.</summary>
    private string? _requestedPath;
    private TurntableMotion? _motion;
    private TurntablePlayer? _player;
    private int _loadVersion;
    private int _cacheVersion;
    private int _shown = -1;
    private int _wanted = -1;
    private volatile bool _decoding;
    private double _decodeScale;
    private uint? _pointerId;
    private double _dragStartX;
    private bool _rendering;
    private long _lastTick;
    /// <summary>
    /// Playback is wanted (a model is shown and, without <see cref="Loop"/>, not finished) and not paused by the host.
    /// Rendering also stops while there is nothing to draw (window hidden, control collapsed) or nothing moves
    /// (manual mode and no drag easing out); <see cref="Wake"/> restarts it.
    /// </summary>
    private bool _playing;
    private XamlRoot? _root;
    public bool Loop { get; set; } = true;
    // A swap chain can obscure a video beneath it in a layered window. Keep popup overlays
    // on the alpha-preserving XAML bitmap path, even when they loop.
    internal bool IsPopupForeground { get; init; }
    // A user's animated WebP may contain incremental patches and alpha blending, unlike a turntable.
    internal bool PlayAsAnimation { get; set; }
    private bool IsTurntable => Loop && !IsPopupForeground && !PlayAsAnimation;
    private bool _composePatches;
    private ModelRotation _rotation;
    public ModelRotation RotationMode
    {
        get => _rotation;
        set
        {
            if (_rotation == value) return;
            _rotation = value;
            Scene.AutoRotateOverride = value switch { ModelRotation.On => true, ModelRotation.Off => false, _ => null };
            Scene.RefreshMotion();
            RefreshMotion();
        }
    }

    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private double _playbackElapsed;
    internal event EventHandler<bool>? ModelAvailabilityChanged;

    public void PauseAnimation()
    {
        _playing = false;
        StopRendering();
    }

    public void ResumeAnimation()
    {
        if (_model is not null && (Loop || _playbackElapsed < _model.Frames.Sum(f => f.DurationMs) / 1000.0)) StartPlayback();
    }

    public DeviceModelView()
    {
        InitializeComponent();
        _ui = DispatcherQueue;
        // Reloaded (e.g. navigating back to the page): load the model and resume playback.
        Loaded += (_, _) =>
        {
            _uiSettings.AnimationsEnabledChanged += OnAnimationsEnabledChanged;
            WatchRoot(XamlRoot);
            if (_model is null && ModelPath is { Length: > 0 })
            {
                _requestedPath = null;
                OnModelPathChanged();
            }
        };
        Unloaded += (_, _) =>
        {
            _uiSettings.AnimationsEnabledChanged -= OnAnimationsEnabledChanged;
            WatchRoot(null);
            Release();
        };
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => Wake());
        SizeChanged += (_, _) => OnSizeChanged();
        KeyDown += OnKeyDown;
        Scene.Ready += (_, _) => RevealScene();
        Scene.Failed += (_, _) =>
        {
            Scene.ScenePath = null;
            Scene.Visibility = Visibility.Collapsed;
            Still.Visibility = Visibility.Visible;
        };
    }

    private void OnAnimationsEnabledChanged(Windows.UI.ViewManagement.UISettings sender, object args) =>
        _ui.TryEnqueue(() => { if (IsLoaded) { RefreshMotion(); Scene.RefreshMotion(); } });

    private void RefreshMotion()
    {
        if (_motion is null) return;
        bool autoplay = Scene.AutoRotateOverride ?? ShellEnvironment.AnimationsEnabled();
        if (_motion.AutoPlay != autoplay)
        {
            StopRendering();
            _pointerId = null;
            Root.ReleasePointerCaptures();
            _motion.AutoPlay = autoplay;
        }
        if (IsTurntable)
        {
            // Only the manual turntable should capture a pointer, claim keyboard focus or
            // advertise dragging. Leave single-play popups and interactive 3D scenes alone.
            IsHitTestVisible = IsTabStop = !autoplay;
            ProtectedCursor = autoplay ? null : InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
            AutomationProperties.SetName(this, Loc.Get(autoplay ? "Home_Model_Automatic" : "Home_Model_Name"));
        }
        Wake();
    }

    /// <summary>The first 3D frame is up: cross-fade from the still image, as HeyMelody does (600 ms).</summary>
    private void RevealScene()
    {
        if (Scene.Visibility != Visibility.Visible) return;
        if (!ShellEnvironment.AnimationsEnabled())
        {
            Scene.Opacity = 1;
            Still.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        var sceneIn = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(600) };
        var stillOut = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 1, To = 0, Duration = TimeSpan.FromMilliseconds(600) };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(sceneIn, Scene);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(sceneIn, "Opacity");
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(stillOut, Still);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(stillOut, "Opacity");
        fade.Children.Add(sceneIn);
        fade.Children.Add(stillOut);
        fade.Completed += (_, _) =>
        {
            if (Scene.Visibility != Visibility.Visible) return;
            Still.Visibility = Visibility.Collapsed;
            Still.Opacity = 1;
        };
        fade.Begin();
    }

    /// <summary>Path of the turntable (animated WebP) or 3D scene (<c>.vfxms</c>).</summary>
    public string? ModelPath
    {
        get => (string?)GetValue(ModelPathProperty);
        set => SetValue(ModelPathProperty, value);
    }

    /// <summary>Diagnostics: what the control is showing.</summary>
    internal string DiagnosticState =>
        Scene.Visibility == Visibility.Visible
            ? $"{Scene.DiagnosticState} still={Still.Visibility}"
            : $"model={(_model is null ? "none" : $"{_model.Frames.Count} frames {_model.CanvasWidth}x{_model.CanvasHeight}")} shown={(_player is { IsPlaying: true } ? _player.Frame : _shown)} automatic={_player?.Presented ?? 0} cache={_cache.Count} keepAll={_keepAll} still={Still.Visibility}";

    /// <summary>Still image used when there is no turntable.</summary>
    public string? ImagePath
    {
        get => (string?)GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    private async void OnModelPathChanged()
    {
        string? path = ModelPath is { Length: > 0 } p ? p : null;
        if (path == _requestedPath) return;
        _requestedPath = path;
        if (path is not null && Platform.Media.Scene3D.VfxScene.IsSceneFile(path))
        {
            ShowScene(path);
            return;
        }
        HideScene();
        int version = ++_loadVersion;
        AnimatedWebp? model = null;
        if (path is not null)
        {
            try
            {
                model = File.Exists(path) ? AnimatedWebp.TryParse(await File.ReadAllBytesAsync(path)) : null;
            }
            catch (IOException)
            {
            }
        }
        if (path != _requestedPath || version != _loadVersion || !IsLoaded) return; // a newer path arrived while this one was loading

        Release();
        _model = PlayAsAnimation || model is { FramesAreIndependent: true } ? model : null;
        bool hasModel = _model is not null;
        ModelBox.Visibility = hasModel ? Visibility.Visible : Visibility.Collapsed;
        Still.Visibility = hasModel ? Visibility.Collapsed : Visibility.Visible;
        ModelAvailabilityChanged?.Invoke(this, hasModel);
        if (_model is null) return;

        // If every patch clears itself the next frame always starts from transparent pixels.
        _composePatches = PlayAsAnimation && !_model.Frames.All(f => f.DisposeToBackground)
            && _model.Frames.Any(f => f.Blend || f.Width != _model.CanvasWidth || f.Height != _model.CanvasHeight);

        ModelCanvas.Width = _model.CanvasWidth;
        ModelCanvas.Height = _model.CanvasHeight;
        _motion = new TurntableMotion(_model.Frames.Select(f => f.DurationMs).ToArray());
        _playbackElapsed = 0;
        PlanCache(_model);
        RefreshMotion();
        _decoderCancel = new CancellationTokenSource();
        var loaded = _model;
        var token = _decoderCancel.Token;
        bool compose = _composePatches;
        _ = Task.Run(() => DecodeLoopAsync(loaded, compose, token));
        ShowFrame(0);
        StartPlayback();
    }

    private void ShowScene(string path)
    {
        Release();
        ModelBox.Visibility = Visibility.Collapsed;
        IsHitTestVisible = IsTabStop = true;
        AutomationProperties.SetName(this, Loc.Get("Home_Model_Name"));
        // No placeholder while the scene loads: the model fades in on its own (the still returns on failure).
        Still.Visibility = Visibility.Collapsed;
        Still.Opacity = 1;
        Scene.Opacity = 0;
        Scene.Visibility = Visibility.Visible;
        Scene.ScenePath = path;
    }

    private void HideScene()
    {
        if (Scene.Visibility == Visibility.Collapsed && Scene.ScenePath is null) return;
        Scene.ScenePath = null;
        Scene.Visibility = Visibility.Collapsed;
        Still.Opacity = 1;
    }

    // ---- rotation --------------------------------------------------------------------------------

    private void StartPlayback()
    {
        _playing = true;
        Wake();
    }

    private void StopRendering()
    {
        if (_player is { IsPlaying: true })
        {
            _player.Pause();
            ModelBox.Visibility = Visibility.Visible;
        }
        if (!_rendering) return;
        CompositionTarget.Rendering -= OnAnimationTick;
        _rendering = false;
    }

    /// <summary>
    /// Input, or the window or control shown again: resume at the next display refresh. Time spent stopped is not
    /// played back (the motion caps each step anyway), as it was not while ticks were skipped before.
    /// </summary>
    private void Wake()
    {
        if (!_playing || _model is null || _motion is null || _canvas is null) return;
        if (!IsLoaded || Visibility != Visibility.Visible || XamlRoot?.IsHostVisible == false)
        {
            StopRendering();
            return;
        }
        if (_rendering || _player is { IsPlaying: true }) return;
        if (IsTurntable && _motion.AutoPlay && _model.Frames.Count > 1)
        {
            _direction = 1;
            if (_player is null)
            {
                _player = new TurntablePlayer(_motion, _model, RequestFrame);
                UpdatePlaybackBackground();
                Root.Children.Add(_player.Control);
            }
            _player.Start(_canvas);
            ModelBox.Visibility = Visibility.Collapsed;
            return;
        }
        ShowFrame(_motion.Frame);
        if (Loop && (_model.Frames.Count == 1 || !_motion.IsMoving)) return;
        _rendering = true;
        _lastTick = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnAnimationTick;
    }

    private void WatchRoot(XamlRoot? root)
    {
        if (ReferenceEquals(root, _root)) return;
        if (_root is not null) _root.Changed -= OnRootChanged;
        _root = root;
        if (_root is not null) _root.Changed += OnRootChanged;
    }

    /// <summary>The window was shown (restored, or opened from the tray), resized or moved to another display scale.</summary>
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (sender.IsHostVisible) { OnSizeChanged(); Wake(); }
        else StopRendering();
    }

    private void OnAnimationTick(object? sender, object args)
    {
        if (_model is null || _motion is null || !IsLoaded || !_playing) { StopRendering(); return; }
        long tick = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(_lastTick, tick).TotalSeconds;
        _lastTick = tick;
        // Nothing to draw while the window is minimised or hidden in the tray: stop until it shows (OnRootChanged) or
        // the control becomes visible again.
        if (Visibility != Visibility.Visible || XamlRoot?.IsHostVisible == false)
        {
            StopRendering();
            return;
        }
        if (!Loop)
        {
            _playbackElapsed += elapsed;
            if (!_motion.AutoPlay || _playbackElapsed >= _model.Frames.Sum(f => f.DurationMs) / 1000.0)
            {
                ShowFrame(_model.Frames.Count - 1);
                _playing = false;
                StopRendering();
                return;
            }
        }
        int before = _motion.Frame;
        _motion.Advance(elapsed);
        int after = _motion.Frame;
        if (after != before) _direction = Step(before, after, _model.Frames.Count);
        if (after != _shown) ShowFrame(after);
        if (!_motion.IsMoving) StopRendering();
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!Loop || _motion is not { AutoPlay: false } || _pointerId is not null ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Root.CapturePointer(e.Pointer)) return;
        _motion.BeginDrag();
        Wake();
        _pointerId = e.Pointer.PointerId;
        _dragStartX = e.GetCurrentPoint(this).Position.X;
        Focus(FocusState.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != _pointerId) return;
        double dx = e.GetCurrentPoint(this).Position.X - _dragStartX;
        RotateDrag(dx);
        e.Handled = true;
    }

    private void RotateDrag(double dx)
    {
        if (_model is null || _motion is null) return;
        int before = _motion.Frame;
        _motion.DragTo(dx, ActualWidth, ShellEnvironment.AnimationsEnabled());
        if (_motion.Frame != before) _direction = Step(before, _motion.Frame, _model.Frames.Count);
        // Pointer events can outnumber display frames. Only present the latest angle at render time.
    }

    /// <summary>+1 or -1: the shorter way round from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static int Step(int from, int to, int count)
    {
        int forward = ((to - from) % count + count) % count;
        return forward <= count / 2 ? 1 : -1;
    }

    /// <summary>The 3D scene's self-test (see <see cref="DeviceSceneView"/>).</summary>
    internal Task ExerciseSceneForDiagnosticsAsync(string output, Action<string> progress) =>
        Scene.ExerciseForDiagnosticsAsync(output, progress);

    /// <summary>Exercises the same drag/decoding/cache path in an off-screen diagnostic window.</summary>
    internal async Task<(int Automatic, int Busy)> ExerciseRotationForDiagnosticsAsync(Action<string> progress)
    {
        bool ModelReceivesInput()
        {
            var center = TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(ActualWidth / 2, ActualHeight / 2));
            return VisualTreeHelper.FindElementsInHostCoordinates(center, XamlRoot.Content).Contains(Root);
        }

        async Task WaitForFrame()
        {
            long deadline = Environment.TickCount64 + 10_000;
            while (_shown != _wanted || _decoding || _model is null)
            {
                if (Environment.TickCount64 > deadline) throw new TimeoutException(DiagnosticState);
                await Task.Delay(10);
            }
        }
        long loadDeadline = Environment.TickCount64 + 10_000;
        while (_model is null) { if (Environment.TickCount64 > loadDeadline) throw new TimeoutException(DiagnosticState); await Task.Delay(10); }
        RotationMode = ModelRotation.On;
        progress("automatic rotation");
        await Task.Delay(350);
        if (IsHitTestVisible || IsTabStop || ProtectedCursor is not null || ModelReceivesInput())
            throw new InvalidOperationException("Automatic rotation accepts input.");
        int presented = _player?.Presented ?? 0;
        await Task.Delay(1000);
        int autoFrames = (_player?.Presented ?? 0) - presented;
        progress("automatic rotation while the UI thread is busy");
        presented = _player?.Presented ?? 0;
        // Model the synchronous title-bar mouse-down loop without taking over the user's mouse.
        Thread.Sleep(350);
        int busyFrames = (_player?.Presented ?? 0) - presented;
        bool fastLoop = _model.Frames.Count > 1 && _model.Frames.All(f => f.DurationMs < 150);
        if (fastLoop && (autoFrames <= 0 || busyFrames <= 0))
            throw new InvalidOperationException($"Rotation stalled (auto={autoFrames}, busy={busyFrames}): " + DiagnosticState);
        progress("hiding, restoring and resizing the animated model");
        Visibility = Visibility.Collapsed;
        presented = _player?.Presented ?? 0;
        await Task.Delay(100);
        if (_player is { IsPlaying: true } || (_player?.Presented ?? 0) != presented)
            throw new InvalidOperationException("Hidden model kept playing.");
        Visibility = Visibility.Visible;
        Height = 160;
        await Task.Delay(500);
        if (fastLoop && (_player?.Presented ?? 0) - presented < 2)
            throw new InvalidOperationException("Rotation did not resume after restoring the model.");
        Height = 400;
        await Task.Delay(300);
        RotationMode = ModelRotation.Off;
        if (!IsHitTestVisible || !IsTabStop || _player is { IsPlaying: true } || !ModelReceivesInput())
            throw new InvalidOperationException("Manual rotation unavailable.");
        PauseAnimation();
        await WaitForFrame();
        var bitmap = _surface;
        _motion!.BeginDrag();
        progress("rotating through cache eviction");
        for (int i = 0; i < 240; i++)
        {
            RotateDrag(i * Math.Max(1, ActualWidth) / 90);
            for (int step = 0; step < 12; step++) _motion!.Advance(0.1);
            ShowFrame(_motion!.Frame);
            await WaitForFrame();
        }
        int cached;
        lock (_cache) cached = _cache.Count;
        if (bitmap is null || !ReferenceEquals(bitmap, _surface)) throw new InvalidOperationException("The surface changed while rotating.");
        if (!_keepAll && cached > _windowCapacity) throw new InvalidOperationException("Frame cache exceeded its bound.");
        progress("clearing displayed frame and resizing");
        ClearCache();
        ShowFrame(30 % _model!.Frames.Count);
        await WaitForFrame();
        Width = 420;
        await Task.Delay(100);
        for (int i = 0; i < 300; i++) RotateDrag(i * 7);
        for (int step = 0; step < 12; step++) _motion!.Advance(0.1);
        ShowFrame(_motion!.Frame);
        await WaitForFrame();
        _motion.EndDrag();
        presented = _player?.Presented ?? 0;
        RotationMode = ModelRotation.On;
        ResumeAnimation();
        await Task.Delay(500);
        if (fastLoop && (_player?.Presented ?? 0) - presented < 2)
            throw new InvalidOperationException("Playback did not resume after dragging.");
        progress("rotation completed");
        return (autoFrames, busyFrames);
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != _pointerId) return;
        _pointerId = null;
        _motion?.EndDrag();
        Root.ReleasePointerCapture(e.Pointer);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!Loop || _motion is not { AutoPlay: false } || e.Key is not (Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Right)) return;
        _motion.Step(e.Key == Windows.System.VirtualKey.Right ? 5 : -5);
        ShowFrame(_motion.Frame);
        Wake();
        e.Handled = true;
    }

    // ---- decoding --------------------------------------------------------------------------------
    //
    // Frames are decoded on a background thread, ahead of playback, at the size they are drawn;
    // the presenter copies ready pixels into one reused bitmap. When every angle fits in
    // the memory budget they are all kept, so after one turn nothing is decoded any more.

    private void ShowFrame(int index)
    {
        if (_player is not { IsPlaying: true } && RequestFrame(index) is { } pixels && _shown != index) Apply(index, pixels);
    }

    private byte[]? RequestFrame(int index)
    {
        if (_model is not { } model || index < 0 || index >= model.Frames.Count) return null;
        Volatile.Write(ref _wanted, index);
        byte[]? pixels;
        bool complete;
        lock (_cache)
        {
            _cache.TryGetValue(index, out pixels);
            complete = _cache.Count + _failed.Count == model.Frames.Count;
            if (pixels is not null && !_keepAll) Touch(index);
        }
        if (!complete && _decoderWake.CurrentCount == 0) _decoderWake.Release();
        return pixels;
    }

    /// <summary>Background decoder: the wanted angle first, then the next ones in the direction of travel.</summary>
    private async Task DecodeLoopAsync(AnimatedWebp model, bool compose, CancellationToken cancellationToken)
    {
        TurntableSurface? canvas = null;
        int lastFrame = -1, canvasVersion = -1;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await _decoderWake.WaitAsync(cancellationToken).ConfigureAwait(false);
                while (_decoderWake.CurrentCount > 0) _decoderWake.Wait(0, CancellationToken.None);
                while (!cancellationToken.IsCancellationRequested && NextToDecode(model, cancellationToken) is { } next)
                {
                    var (index, scale, version) = next;
                    _decoding = true;
                    byte[]? pixels;
                    if (compose)
                    {
                        // Keep the rolling canvas on the decoder thread. Skipping frames on a busy
                        // UI thread must still apply every patch since the last presented frame.
                        if (canvas is null || canvasVersion != version)
                        {
                            canvas = new TurntableSurface(model, scale);
                            canvasVersion = version;
                            lastFrame = -1;
                        }
                        if (index <= lastFrame) lastFrame = -1;
                        pixels = null;
                        while (lastFrame < index && version == Volatile.Read(ref _cacheVersion))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int nextIndex = lastFrame + 1;
                            var patch = await DecodeFrameAsync(model, nextIndex, scale).ConfigureAwait(false);
                            var previous = lastFrame < 0 ? null : model.Frames[lastFrame];
                            lastFrame = nextIndex;
                            if (patch is not null && canvas.Append(previous, model.Frames[nextIndex], patch) && nextIndex == index)
                                pixels = (byte[])canvas.Pixels.Clone();
                        }
                    }
                    else pixels = await DecodeFrameAsync(model, index, scale).ConfigureAwait(false);
                    _decoding = false;
                    lock (_cache)
                    {
                        if (cancellationToken.IsCancellationRequested || version != _cacheVersion) continue;
                        // Never spin on an undecodable frame. A reload or scale change resets failures.
                        if (pixels is null) { _failed.Add(index); continue; }
                        Remember(index, pixels);
                    }
                    if (Volatile.Read(ref _player) is not { IsPlaying: true } && Volatile.Read(ref _wanted) == index)
                        _ui.TryEnqueue(DispatcherQueuePriority.High, () => ShowReady(model, index));
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _decoding = false;
        }
    }

    private void ShowReady(AnimatedWebp model, int index)
    {
        if (!ReferenceEquals(model, _model) || _wanted != index) return;
        ShowFrame(index);
    }

    /// <summary>The wanted frame if missing, else the first missing frame of the prefetch window.</summary>
    private (int Index, double Scale, int Version)? NextToDecode(AnimatedWebp model, CancellationToken ct)
    {
        int wanted = Volatile.Read(ref _wanted);
        if (wanted < 0) return null;
        int count = model.Frames.Count;
        int direction = !_composePatches && Volatile.Read(ref _direction) < 0 ? -1 : 1;
        int window = _keepAll ? count : PrefetchFrames;
        lock (_cache)
        {
            if (ct.IsCancellationRequested) return null;
            for (int i = 0; i < window; i++)
            {
                int index = ((wanted + direction * i) % count + count) % count;
                if (!_cache.ContainsKey(index) && !_failed.Contains(index)) return (index, _decodeScale, _cacheVersion);
            }
        }
        return null;
    }

    private static async Task<byte[]?> DecodeFrameAsync(AnimatedWebp model, int index, double scale)
    {
        try
        {
            var frame = model.Frames[index];
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(model.ToStillWebp(index).AsBuffer()).AsTask().ConfigureAwait(false);
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask().ConfigureAwait(false);
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)TurntableSurface.ScaledSize(frame.Width, scale),
                ScaledHeight = (uint)TurntableSurface.ScaledSize(frame.Height, scale),
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            var data = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask().ConfigureAwait(false);
            return data.DetachPixelData();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // A frame Windows cannot decode: keep showing the last good one.
            return null;
        }
    }

    private double DecodeScale(AnimatedWebp model) =>
        TurntableSurface.DecodeScale(model, ActualWidth, ActualHeight, XamlRoot?.RasterizationScale ?? 1);

    /// <summary>Keeps every angle when they fit the budget; otherwise a window ahead of playback.</summary>
    private void PlanCache(AnimatedWebp model)
    {
        double scale = DecodeScale(model);
        var canvas = new TurntableSurface(model, scale);
        long bytes = _composePatches ? (long)canvas.Pixels.Length * model.Frames.Count
            : model.Frames.Sum(f => (long)TurntableSurface.ScaledSize(f.Width, scale) * TurntableSurface.ScaledSize(f.Height, scale) * 4);
        lock (_cache)
        {
            ClearCache();
            _decodeScale = scale;
            _keepAll = bytes <= KeepAllBudgetBytes;
            // Fit the sliding window into the same budget even for oversized custom resources.
            // At the 1536 px cap there is still room for prefetch plus the current angle.
            _windowCapacity = (int)Math.Clamp(KeepAllBudgetBytes / canvas.Pixels.Length, PrefetchFrames + 1, CacheCapacity);
        }
        _canvas = canvas;
        _surface = null;
        _shown = -1;
        FrameImage.Width = model.CanvasWidth;
        FrameImage.Height = model.CanvasHeight;
    }

    private void OnSizeChanged()
    {
        if (_model is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        double fit = DecodeScale(_model);
        // Re-decode at the new size when it changed noticeably.
        if (Math.Abs(fit - _decodeScale) / Math.Max(_decodeScale, 0.01) > 0.15)
        {
            PlanCache(_model);
            if (_player is { IsPlaying: true }) _player.SetSurface(_canvas);
            else ShowFrame(Math.Max(_wanted, 0));
        }
    }

    /// <summary>Air5 Pro has hundreds of changing crop rectangles. Keep the XAML image and its bitmap fixed.</summary>
    private void Apply(int index, byte[] pixels)
    {
        var frame = _model!.Frames[index];
        if (_canvas is null || (!_composePatches && !_canvas.Draw(frame, pixels))) return;
        if (_surface is null)
        {
            _surface = new WriteableBitmap(_canvas.Width, _canvas.Height);
            FrameImage.Source = _surface;
        }
        var source = _composePatches ? pixels : _canvas.Pixels;
        source.CopyTo(0, _surface.PixelBuffer, 0, source.Length);
        _surface.Invalidate();
        _shown = index;
    }

    private void Remember(int index, byte[] pixels)
    {
        _cache[index] = pixels;
        if (_keepAll) return;
        Touch(index);
        int shown = Volatile.Read(ref _shown);
        while (_cache.Count > _windowCapacity && _recent.Last is { } oldest)
        {
            var victim = oldest.Value == shown ? oldest.Previous : oldest;
            if (victim is null) break;
            _recent.Remove(victim);
            _cache.Remove(victim.Value);
        }
    }

    private void Touch(int index)
    {
        _recent.Remove(index);
        _recent.AddFirst(index);
    }

    private void ClearCache()
    {
        lock (_cache)
        {
            _cacheVersion++;
            _cache.Clear();
            _failed.Clear();
            _recent.Clear();
        }
    }

    private void Release()
    {
        _loadVersion++;
        _playing = false;
        StopRendering();
        _player?.Dispose();
        _player = null;
        _decoderCancel?.Cancel();
        _decoderCancel = null;
        _pointerId = null;
        _motion = null;
        Root.ReleasePointerCaptures();
        ProtectedCursor = null;
        ClearCache();
        FrameImage.Source = null;
        _surface = null;
        _canvas = null;
        _model = null;
        _shown = -1;
        _wanted = -1;
    }
}
