// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Bluetooth.Gatt;
using EncoDeck.Bluetooth.LeAudio;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Connection;
using EncoDeck.Core.Devices;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Brands.Sony;
using EncoDeck.Protocol.Brands.Xiaomi;
using EncoDeck.Protocol.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Bluetooth.Control;

/// <summary>
/// Owns the control channel lifecycle for one device:
/// <code>
///   link down ──► PairedNotConnected / Disconnected (wait for link)
///   link up   ──► ControlConnecting ──ok──► ControlReady ──drop──► Reconnecting (backoff) ─┐
///                        │                                                                 │
///                        └─fail─► Reconnecting (bounded exponential backoff) ◄────────────┘
///                                     └─retries exhausted / service missing─► ControlUnavailable
///                                          (until the user retries or the link reconnects)
/// </code>
/// There is never more than one connection attempt in flight and never an unbounded retry loop.
/// <para>
/// Earbuds that accept only one control connection at a time (Xiaomi / Redmi: while this PC holds it, the phone's
/// Xiaomi Earbuds app shows them as disconnected) skip automatic reads when multipoint is known to be on.
/// Otherwise they get one background read per link. A manual retry or command can still open the channel.
/// After release, <see cref="DeviceConnectionState.ControlReady"/> keeps the last fully discovered values.
/// </para>
/// </summary>
public sealed class ControlChannelSupervisor : IAsyncDisposable
{
    /// <summary>Settle time after Windows reports the link up before opening RFCOMM.</summary>
    public static readonly TimeSpan DefaultLinkSettleDelay = TimeSpan.FromSeconds(1);

    /// <summary>How long an expected radio restart (LDAC on the X5s Pro) may keep the supervisor retrying.</summary>
    private static readonly TimeSpan LinkRestartGrace = TimeSpan.FromSeconds(30);

    private readonly DeviceIdentity _identity;
    private readonly IControllableProfile _profile;
    private readonly ILinkStateSource _link;
    private readonly IChannelConnector _connector;
    private readonly IDeviceStateStore _store;
    private readonly ReconnectPolicy _policy;
    private readonly Func<bool> _allowExperimental;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly IProtocolTrace? _trace;
    private readonly TimeSpan _linkSettleDelay;
    /// <summary>What a down link shows instead of "not connected" (disconnected in EncoDeck, followed through BlueCaster only).</summary>
    private readonly DeviceConnectionState? _idleState;
    private readonly CancellationTokenSource _lifetime = new();
    /// <summary>
    /// Completes when the supervisor is disposed. One task for the whole lifetime: a fresh
    /// <c>Task.Delay(Infinite, ct)</c> per wait would leave its token registration behind until dispose.
    /// </summary>
    private readonly Task _stopped;
    private readonly Lock _gate = new();
    private TaskCompletionSource _wake = NewWake();
    private bool _manualRetry;
    private Task? _loop;
    private IDeviceController? _controller;
    private Guid? _preferredSonyService;
    private bool _xiaomiAvoidGatt;

    /// <summary>How long a shared control channel stays open after initialization or the last command.</summary>
    public static readonly TimeSpan DefaultIdleRelease = TimeSpan.FromMilliseconds(500);

    /// <summary>The earbuds take one control connection at a time; see the class remarks.</summary>
    private readonly bool _sharesControl;
    private readonly TimeSpan _idleRelease;
    private int _leases;
    private DateTimeOffset _lastActivity;
    private bool _readySinceLink;
    private int _leaseRequested;
    private TaskCompletionSource _stateChanged = NewWake();

    public ControlChannelSupervisor(
        DeviceIdentity identity,
        IControllableProfile profile,
        ILinkStateSource link,
        IChannelConnector connector,
        IDeviceStateStore store,
        ReconnectPolicy? policy = null,
        Func<bool>? allowExperimental = null,
        ILoggerFactory? loggers = null,
        TimeProvider? time = null,
        IProtocolTrace? trace = null,
        TimeSpan? linkSettleDelay = null,
        DeviceConnectionState? idleState = null,
        TimeSpan? idleRelease = null)
    {
        _idleState = idleState;
        _sharesControl = profile.Brand == "xiaomi";
        _idleRelease = idleRelease ?? DefaultIdleRelease;
        _identity = identity;
        _profile = profile;
        _link = link;
        _connector = connector;
        _store = store;
        _policy = policy ?? ReconnectPolicy.Default;
        _allowExperimental = allowExperimental ?? (() => false);
        _loggers = loggers ?? NullLoggerFactory.Instance;
        _logger = _loggers.CreateLogger<ControlChannelSupervisor>();
        _time = time ?? TimeProvider.System;
        _trace = trace;
        _linkSettleDelay = linkSettleDelay ?? DefaultLinkSettleDelay;
        _stopped = Task.Delay(Timeout.Infinite, _lifetime.Token);
        _link.ConnectionChanged += OnLinkChanged;
        _link.TransportChanged += OnTransportChanged;
        _link.LinkDetailsChanged += OnLinkDetailsChanged;
    }

    /// <summary>The controller while the channel is ready; null otherwise.</summary>
    public IDeviceController? Controller
    {
        get { lock (_gate) return _controller; }
    }

    /// <summary>Raised when the link goes from down to up (not for the initial state).</summary>
    public event EventHandler? LinkConnected;

    /// <summary>Raised when the case lid opens while connected (official pop-up trigger).</summary>
    public event EventHandler? CaseLidOpened;

    public void Start()
    {
        if (_loop is not null) return;
        _loop = Task.Run(() => RunAsync(_lifetime.Token));
    }

    /// <summary>User-initiated retry: resets the backoff and reconnects now.</summary>
    public void RequestReconnect()
    {
        // A request made while disconnected must not take control from the phone on a later link.
        if (_sharesControl && !_link.IsConnected) return;
        lock (_gate) _manualRetry = true;
        Wake();
    }

    /// <summary>Whether the control channel is released when idle, so commands must go through <see cref="AcquireLease"/>.</summary>
    public bool ReleasesWhenIdle => _sharesControl;

    /// <summary>
    /// Keeps a shared control channel open (and opens it when it was released) until the lease is disposed. Take it
    /// before reading <see cref="Controller"/>, then <see cref="WaitForControllerAsync"/> when that is null.
    /// </summary>
    public IDisposable AcquireLease()
    {
        bool reopen;
        lock (_gate)
        {
            _leases++;
            reopen = _sharesControl && _controller is null;
        }
        if (reopen)
        {
            Interlocked.Exchange(ref _leaseRequested, 1);
            Wake();
        }
        return new Lease(this);
    }

    private void ReleaseLease()
    {
        lock (_gate)
        {
            _leases--;
            _lastActivity = _time.GetUtcNow();
        }
        // Restarts the idle timer of the session being served.
        Wake();
    }

    private sealed class Lease(ControlChannelSupervisor owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) owner.ReleaseLease();
        }
    }

    /// <summary>
    /// Waits until the control channel is ready (null when the link is down, retries end in ControlUnavailable or
    /// <paramref name="timeout"/> passes). For shared channels reopened by <see cref="AcquireLease"/>.
    /// </summary>
    public async Task<IDeviceController?> WaitForControllerAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var deadline = _time.GetUtcNow() + timeout;
        bool changed = false;
        while (true)
        {
            Task signal;
            lock (_gate)
            {
                if (_controller is { } ready) return ready;
                signal = _stateChanged.Task;
            }
            if (!_link.IsConnected || _held) return null;
            // A ControlUnavailable from before the lease is stale: the lease starts the retries over.
            if (changed && _store.Current.Connection == DeviceConnectionState.ControlUnavailable) return null;
            var remaining = deadline - _time.GetUtcNow();
            if (remaining <= TimeSpan.Zero || cancellationToken.IsCancellationRequested) return null;
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await Task.WhenAny(signal, _stopped, Task.Delay(remaining, _time, timer.Token)).ConfigureAwait(false);
            timer.Cancel();
            if (_lifetime.IsCancellationRequested) return null;
            changed |= signal.IsCompleted;
        }
    }

    private bool PhonePriority => _sharesControl && _store.Current is { Device: { } device } state
        && device.DeviceId == _identity.DeviceId
        && state.Toggles.GetValueOrDefault(DeviceToggle.DualDeviceConnection) is { Value: true } dual
        && (dual.IsConfirmed || dual.Source == StateSource.Cache);

    private TimeSpan IdleTimeout => PhonePriority ? TimeSpan.Zero : _idleRelease;

    private bool CanRetryAutomatically
    {
        get
        {
            if (!_sharesControl) return true;
            lock (_gate) return _leases > 0;
        }
    }

    /// <summary>For a served shared session nothing needs: how long until it is released (zero: now); null while needed.</summary>
    private TimeSpan? IdleReleaseIn()
    {
        if (!_sharesControl) return null;
        lock (_gate)
        {
            if (_leases > 0) return null;
            var remaining = IdleTimeout - (_time.GetUtcNow() - _lastActivity);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }

    private volatile bool _held;

    /// <summary>
    /// Stops opening the control channel (and paging) once the current session ends, while that session stays usable:
    /// the earbuds are about to be handed over to another device, and reconnecting would bring them back to this PC.
    /// </summary>
    public void HoldReconnects() => _held = true;

    private int _pageRequested;

    /// <summary>
    /// With the link down, tries to open control once anyway: connecting Classic RFCOMM pages the earbuds. For earbuds
    /// on LE Audio that only come back when this PC reconnects Classic (Enco X4); asked for at moments when they are
    /// likely in use (EncoDeck started, the system resumed, a reconnect), never periodically.
    /// </summary>
    public void RequestPage()
    {
        Interlocked.Exchange(ref _pageRequested, 1);
        Wake();
    }

    private int _transportChanged;
    private int _linkDetailsChanged;

    private void OnLinkDetailsChanged(object? sender, EventArgs e)
    {
        UpdateTransport();
        var links = _link.LeAudioLinks;
        _logger.LogInformation("LE links: primary bonded={PrimaryBonded} connected={PrimaryConnected}; secondary bonded={SecondaryBonded} connected={SecondaryConnected}; audio streaming unverified",
            links.PrimaryBonded, links.PrimaryConnected, links.SecondaryBonded, links.SecondaryConnected);
        // A second ear returning should wake exhausted control, without tearing down healthy control.
        if (Controller is null)
        {
            Interlocked.Exchange(ref _linkDetailsChanged, 1);
            Wake();
        }
    }

    private void OnTransportChanged(object? sender, EventArgs e)
    {
        UpdateTransport();
        // E.g. the LE Audio link came up after a Classic-only reconnect: try control again.
        Interlocked.Exchange(ref _transportChanged, 1);
        Wake();
    }

    private void UpdateTransport()
    {
        bool leAudio = _link.IsLeAudio, bonded = _link.IsLeAudioBonded;
        var links = _link.LeAudioLinks;
        _store.TryUpdate(_identity.DeviceId, s => s.IsLeAudio == leAudio && s.IsLeAudioBonded == bonded && s.LeAudioLinks == links ? s : s with
        {
            IsLeAudio = leAudio, IsLeAudioBonded = bonded, LeAudioLinks = links,
        });
    }

    private void OnLinkChanged(object? sender, bool connected)
    {
        _logger.LogInformation("Bluetooth link {State}", connected ? "up" : "down");
        if (connected) LinkConnected?.Invoke(this, EventArgs.Empty);
        Wake();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        int attempt = 0;
        bool exhausted = false;
        bool everLinked = false;
        bool linkWasUp = false;
        bool firstIteration = true;
        bool initialRead = false;
        DateTimeOffset? restartSince = null;

        while (!ct.IsCancellationRequested)
        {
            var wake = CurrentWake();

            if (_held)
            {
                Interlocked.Exchange(ref _pageRequested, 0);
                await WaitAsync(wake, null, ct).ConfigureAwait(false);
                continue;
            }

            if (!_link.IsConnected)
            {
                attempt = 0;
                exhausted = false;
                linkWasUp = false;
                if (_sharesControl) TakeManualRetry();
                firstIteration = false;
                _readySinceLink = false;
                SetConnection(_idleState ?? (everLinked ? DeviceConnectionState.Disconnected : DeviceConnectionState.PairedNotConnected));
                if (Interlocked.Exchange(ref _pageRequested, 0) == 1 && !PhonePriority)
                {
                    _logger.LogInformation("Link down: paging the earbuds once over Classic control");
                    // Serves the session if it opens; otherwise back to waiting for the link.
                    await ConnectAndServeAsync(ct, backgroundRead: _sharesControl).ConfigureAwait(false);
                    continue;
                }
                await WaitAsync(wake, null, ct).ConfigureAwait(false);
                continue;
            }

            if (!linkWasUp)
            {
                // Fresh link: forget earlier failures. Unless the link was already up when we started,
                // give Windows a moment to finish profile setup before opening RFCOMM.
                linkWasUp = true;
                everLinked = true;
                attempt = 0;
                exhausted = false;
                _readySinceLink = false;
                bool standby = PhonePriority;
                initialRead = _sharesControl && !standby;
                if (standby) _logger.LogInformation("Xiaomi multipoint enabled: leaving control to the phone until requested");
                SetConnection(standby ? DeviceConnectionState.ControlStandby : DeviceConnectionState.AudioConnected);
                if (!firstIteration)
                {
                    await WaitAsync(wake, _linkSettleDelay, ct).ConfigureAwait(false);
                    continue;
                }
            }
            firstIteration = false;

            bool manualRetry = TakeManualRetry();
            if (manualRetry | Interlocked.Exchange(ref _transportChanged, 0) == 1 | Interlocked.Exchange(ref _linkDetailsChanged, 0) == 1
                | Interlocked.Exchange(ref _leaseRequested, 0) == 1)
            {
                attempt = 0;
                exhausted = false;
            }

            if (exhausted)
            {
                SetConnection(DeviceConnectionState.ControlUnavailable);
                await WaitAsync(wake, null, ct).ConfigureAwait(false);
                continue;
            }

            if (!initialRead && !manualRetry && !CanRetryAutomatically)
            {
                // Keep cached controls usable once we've read them. A failed first read exposes the Retry action.
                if (_store.Current.Connection is DeviceConnectionState.ControlConnecting or DeviceConnectionState.Reconnecting)
                    SetConnection(_readySinceLink ? DeviceConnectionState.ControlReady : DeviceConnectionState.ControlUnavailable);
                await WaitAsync(wake, null, ct).ConfigureAwait(false);
                continue;
            }

            bool backgroundRead = initialRead && !manualRetry && !CanRetryAutomatically;
            initialRead = false;
            // Cached controls stay available while a lease opens a new session.
            if (!_sharesControl || _store.Current.Connection != DeviceConnectionState.ControlReady)
                SetConnection(DeviceConnectionState.ControlConnecting);
            var outcome = await ConnectAndServeAsync(ct, reuseCapabilities: _sharesControl && _readySinceLink && !manualRetry,
                backgroundRead: backgroundRead).ConfigureAwait(false);
            if (ct.IsCancellationRequested) break;

            switch (outcome)
            {
                case ServeOutcome.EndedByLinkOrUser:
                case ServeOutcome.Released:
                    attempt = 0;
                    continue;
                case ServeOutcome.Permanent:
                    exhausted = true;
                    continue;
            }

            if (!CanRetryAutomatically)
            {
                // Lost (or not reopened) while nothing needs it, e.g. another host took it: no retries until wanted.
                attempt = 0;
                continue;
            }
            if (PhonePriority)
            {
                // A waiting command must fail promptly instead of competing with the phone through the retry loop.
                exhausted = true;
                continue;
            }
            attempt++;
            if (_store.Current.LinkRestarting && restartSince is null) restartSince = _time.GetUtcNow();
            if (_store.Current.LinkRestarting && _time.GetUtcNow() - restartSince > LinkRestartGrace)
            {
                // They never came back (switched off, out of range): fall back to the normal retry policy.
                _logger.LogWarning("Earbuds did not return within {Grace} s of an expected restart", (int)LinkRestartGrace.TotalSeconds);
                _store.TryUpdate(_identity.DeviceId, s => s with { LinkRestarting = false });
            }
            if (!_store.Current.LinkRestarting) restartSince = null;
            else
            {
                // The earbuds restart their radio for this setting (LDAC): wait for them to come back
                // instead of counting failed attempts towards giving up.
                attempt = 0;
                exhausted = false;
                var restartWake = CurrentWake();
                if (EventPendingSinceAttempt()) continue;
                SetConnection(DeviceConnectionState.Reconnecting);
                await WaitAsync(restartWake, _policy.GetDelay(1) ?? TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                continue;
            }
            if (_policy.GetDelay(attempt) is not { } delay)
            {
                _logger.LogWarning("Control channel retries exhausted after {Attempts} attempts", attempt - 1);
                exhausted = true;
                continue;
            }
            // The wake is taken before checking for events, so one arriving in between still ends the wait.
            var backoffWake = CurrentWake();
            if (EventPendingSinceAttempt())
            {
                // Something happened while the attempt was in flight (RFCOMM/GATT opens can take 10-15 s): its wake
                // fired then and was not seen by this wait. Re-evaluate now instead of sitting out the whole backoff
                // showing Reconnecting for a link that is gone, or ignoring the user's Retry.
                _logger.LogInformation("Control channel attempt {Attempt} failed; an event during the attempt skips the backoff", attempt);
                continue;
            }
            _logger.LogInformation("Control channel attempt {Attempt} failed; retrying in {Delay} ms", attempt, (int)delay.TotalMilliseconds);
            SetConnection(DeviceConnectionState.Reconnecting);
            await WaitAsync(backoffWake, delay, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether something that must not wait out the backoff happened during a failed attempt: the link went down,
    /// reconnects were held, or the user asked to retry. Only peeks; the top of the loop consumes them, and each leads
    /// to a wait of its own or is user-driven, so skipping the backoff cannot spin. Transport / LE link-detail changes
    /// are deliberately not included: they can fire as a side effect of every attempt (paging Classic moves the LE
    /// links), and skipping the backoff for them could retry back to back; their flags stay set and still reset the
    /// attempt count once the backoff ends.
    /// </summary>
    private bool EventPendingSinceAttempt()
    {
        if (!_link.IsConnected || _held) return true;
        return HasManualRetry();
    }

    /// <summary>A transport change ends the session unless this session stays valid across it (then it is consumed).</summary>
    private bool TransportChangeEndsSession(bool keep)
    {
        if (Volatile.Read(ref _transportChanged) == 0) return false;
        if (!keep) return true;
        Interlocked.Exchange(ref _transportChanged, 0);
        return false;
    }

    private enum ServeOutcome
    {
        /// <summary>Retry with backoff.</summary>
        Failed,
        /// <summary>Do not retry automatically (e.g. no control service on this device).</summary>
        Permanent,
        /// <summary>Session ended because the link dropped or the user asked to reconnect.</summary>
        EndedByLinkOrUser,
        /// <summary>A shared control channel was closed after its idle timeout.</summary>
        Released,
    }

    private async Task<ServeOutcome> ConnectAndServeAsync(CancellationToken ct, bool reuseCapabilities = false, bool backgroundRead = false)
    {
        ChannelOpenResult open;
        try
        {
            var services = _profile.ControlServiceUuids;
            // A single LE earbud can answer MMA over GATT without a Classic control link.
            // Avoid paging stale SPP endpoints before trying the already-connected LE identity,
            // unless the last handshake over MMA GATT failed: then SPP goes first and GATT stays the fallback.
            if (_profile.Brand == "xiaomi" && _link.IsLeAudio)
                services = services.OrderBy(uuid => (uuid == XiaomiProtocol.MmaGattServiceUuid) == _xiaomiAvoidGatt ? 1 : 0).ToArray();
            if (_profile.Brand == "sony" && _preferredSonyService is { } preferred)
                services = services.OrderBy(uuid => uuid == preferred ? 0 : 1).ToArray();
            open = await _connector.OpenAsync(_identity.DeviceId, services, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ServeOutcome.EndedByLinkOrUser;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Opening the control channel threw");
            SetError("Could not open the control channel.");
            return ServeOutcome.Failed;
        }

        if (open.Status != ChannelOpenStatus.Opened || open.Channel is null)
        {
            _logger.LogInformation("Control channel not opened: {Status} {Detail}", open.Status, open.Detail);
            SetError(open.ResourceKey is not null ? open.Detail ?? "Could not open the control channel." : open.Status switch
            {
                ChannelOpenStatus.ServiceNotFound => "The earbuds do not expose a supported control service.",
                ChannelOpenStatus.AccessDenied => "Windows denied access to the Bluetooth device.",
                ChannelOpenStatus.ControlEndpointNotFound => open.Detail ?? "The Bluetooth LE control endpoint was not found.",
                ChannelOpenStatus.ClassicInsteadOfLeAudio => open.Detail ?? "The earbuds reconnected over Classic Bluetooth instead of LE Audio.",
                _ => "Could not open the control channel.",
            }, open.ResourceKey ?? open.Status switch
            {
                ChannelOpenStatus.ControlEndpointNotFound => "Error_ControlEndpointNotFound",
                ChannelOpenStatus.ClassicInsteadOfLeAudio => "Error_LeAudioOnClassic",
                _ => null,
            });
            return open.Status is ChannelOpenStatus.ServiceNotFound or ChannelOpenStatus.AccessDenied or ChannelOpenStatus.ControlEndpointNotFound
                ? ServeOutcome.Permanent : ServeOutcome.Failed;
        }

        _logger.LogInformation("Control channel opened: {Channel}", open.Channel.Description);
        // OPPO control over Classic RFCOMM does not depend on whether Windows plays LE Audio, and it keeps the Classic
        // link up: closing it to reconnect drops that link, and the earbuds drop their LE links with it (Enco X4).
        bool keepOnTransportChange = _profile.Brand == "oppo" && open.Channel is EncoDeck.Bluetooth.Rfcomm.RfcommByteChannel;

        // Reconnecting: start from the model and settings the earbuds had (the UI keeps showing them).
        var profile = _store.Current is { Profile: IControllableProfile current } state && state.Device?.DeviceId == _identity.DeviceId && current.Brand == _profile.Brand ? current : _profile;
        IDeviceController? controller = null;
        try
        {
            controller = profile.CreateController(open.Channel, new ControllerContext(_identity, _store, _allowExperimental, _loggers, _time, _trace)
            {
                ReuseDiscoveredCapabilities = reuseCapabilities,
                BackgroundRead = backgroundRead,
                // The same RFCOMM session can outlive a Classic → LC3 switch. Check the live link on demand.
                OpenPrimaryGatt = keepOnTransportChange ? OpenPrimaryGattAsync : null,
            });
            var closed = controller.Closed;
            controller.CaseLidOpened += (_, _) => CaseLidOpened?.Invoke(this, EventArgs.Empty);
            bool initialized = await controller.InitializeAsync(ct).ConfigureAwait(false);

            if (!initialized)
            {
                AdvanceService(open.ServiceUuid);
                SetError(closed.IsCompleted
                    ? "The control channel closed during the handshake."
                    : "The earbuds did not answer the control handshake.");
                return ServeOutcome.Failed;
            }

            if (backgroundRead && (PhonePriority || controller is BrandControllerBase { DiscoveryDeferred: true }))
            {
                // The automatic probe stopped after reading multipoint. Never hand a half-discovered controller
                // to a command arriving during the probe: the next loop will open a full session for it.
                _logger.LogInformation("Xiaomi multipoint enabled or not confirmed off: deferring settings discovery to a manual request");
                if (_link.IsConnected) SetConnection(DeviceConnectionState.ControlStandby);
                return ServeOutcome.Released;
            }
            if (!_link.IsConnected || ct.IsCancellationRequested || TransportChangeEndsSession(keepOnTransportChange)) return ServeOutcome.EndedByLinkOrUser;
            if (closed.IsCompleted)
            {
                AdvanceService(open.ServiceUuid);
                SetError("The control channel closed during the handshake.");
                return ServeOutcome.Failed;
            }

            lock (_gate)
            {
                _controller = controller;
                _lastActivity = _time.GetUtcNow();
            }
            if (_profile.Brand == "sony") _preferredSonyService = open.ServiceUuid;
            _xiaomiAvoidGatt = false;
            _readySinceLink = true;
            SetConnection(DeviceConnectionState.ControlReady);
            _store.TryUpdate(_identity.DeviceId, s => s with { LastError = null });

            while (true)
            {
                var wake = CurrentWake();
                if (IdleReleaseIn() is { } releaseIn)
                {
                    if (releaseIn <= TimeSpan.Zero && TryReleaseIdle()) return ServeOutcome.Released;
                    using var idleTimer = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    await Task.WhenAny(closed, wake.Task, _stopped, Task.Delay(releaseIn > TimeSpan.Zero ? releaseIn : _idleRelease, _time, idleTimer.Token)).ConfigureAwait(false);
                    idleTimer.Cancel();
                }
                else
                {
                    await Task.WhenAny(closed, wake.Task, _stopped).ConfigureAwait(false);
                }
                if (ct.IsCancellationRequested) return ServeOutcome.EndedByLinkOrUser;
                if (closed.IsCompleted)
                {
                    _logger.LogInformation("Control channel closed while the link is {Link}", _link.IsConnected ? "up" : "down");
                    return _link.IsConnected ? ServeOutcome.Failed : ServeOutcome.EndedByLinkOrUser;
                }
                if (!_link.IsConnected) return ServeOutcome.EndedByLinkOrUser;
                if (HasManualRetry()) return ServeOutcome.EndedByLinkOrUser;
                if (TransportChangeEndsSession(keepOnTransportChange)) return ServeOutcome.EndedByLinkOrUser;
                // Spurious wake (e.g. duplicate link-up event): keep serving.
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ServeOutcome.EndedByLinkOrUser;
        }
        catch (Exception ex)
        {
            if (_controller is null) AdvanceService(open.ServiceUuid);
            _logger.LogWarning(ex, "Initializing or serving the control channel failed");
            SetError("The control handshake failed.");
            return ServeOutcome.Failed;
        }
        finally
        {
            lock (_gate) _controller = null;
            if (controller is not null) await controller.DisposeAsync().ConfigureAwait(false);
            else await open.Channel.DisposeAsync().ConfigureAwait(false);
        }
    }

    private Task<ChannelOpenResult> OpenPrimaryGattAsync(CancellationToken ct)
    {
        ulong address = _identity.Address.Value;
        // Abort the whole operation during a handover, including any fallback to RFCOMM.
        if (_held || !_link.IsConnected || !_link.IsLeAudio || _link.IsViaBridge
            || LeAudioLink.IsPairingChanging(address) || LeAudioLink.IsPairingOperationRunning(address))
            throw new OperationCanceledException("The Bluetooth connection is changing.");
        if (_link.LeAudioLinks is not { PrimaryBonded: true, PrimaryConnected: true })
            return Task.FromResult(ChannelOpenResult.Failed(ChannelOpenStatus.DeviceUnreachable, "No active primary LE Audio link."));

        return OppoGattByteChannel.OpenAsync(address, ct, includeSecondary: false);
    }

    /// <summary>
    /// Takes the controller away for an idle release unless a lease arrived in the meantime: leases are
    /// counted under the same lock, so a command never gets a controller that is about to be disposed.
    /// </summary>
    private bool TryReleaseIdle()
    {
        lock (_gate)
        {
            if (_leases > 0 || _time.GetUtcNow() - _lastActivity < IdleTimeout) return false;
            _controller = null;
        }
        _logger.LogInformation("Releasing the idle control channel so other devices (the phone's app) can use it; audio stays connected");
        return true;
    }

    /// <summary>After a failed handshake, prefers another control service for the next attempt.</summary>
    private void AdvanceService(Guid? failed)
    {
        if (_profile.Brand == "xiaomi")
        {
            // A write the LE identity never acknowledged can keep its GATT bearer busy for the ATT timeout;
            // a Classic SPP link, when one is up, does not share it. Alternates while neither answers.
            _xiaomiAvoidGatt = failed == XiaomiProtocol.MmaGattServiceUuid;
            if (_link.IsLeAudio)
                _logger.LogInformation("Xiaomi handshake failed on {Service}; next attempt tries {Next} first", failed, _xiaomiAvoidGatt ? "SPP" : "MMA GATT");
            return;
        }
        if (_profile.Brand != "sony" || failed is not { } uuid || !SonyAkgProfiles.IsControlService(uuid)) return;
        _preferredSonyService = _profile.ControlServiceUuids.FirstOrDefault(candidate => candidate != uuid);
        _logger.LogInformation("Sony handshake failed on {Service}; next attempt prefers {NextService}", uuid, _preferredSonyService);
    }

    private bool TakeManualRetry()
    {
        lock (_gate)
        {
            bool value = _manualRetry;
            _manualRetry = false;
            return value;
        }
    }

    private bool HasManualRetry()
    {
        lock (_gate) return _manualRetry;
    }

    private void SetConnection(DeviceConnectionState state)
    {
        bool leAudio = _link.IsLeAudio, bonded = _link.IsLeAudioBonded, viaBridge = _link.IsConnected && _link.IsViaBridge;
        var links = _link.LeAudioLinks;
        bool changed = false;
        _store.TryUpdate(_identity.DeviceId, s =>
        {
            changed = s.Connection != state;
            return s.Connection == state && s.IsLeAudio == leAudio && s.IsLeAudioBonded == bonded && s.LeAudioLinks == links && s.LinkViaBridge == viaBridge
                ? s : s with
                {
                    Connection = state, IsLeAudio = leAudio, IsLeAudioBonded = bonded, LeAudioLinks = links, LinkViaBridge = viaBridge,
                    // An expected restart (the X5s Pro on an LDAC change) clears once the new session is up.
                    LinkRestarting = s.LinkRestarting && state != DeviceConnectionState.ControlReady,
                };
        });
        // Wakes WaitForControllerAsync: on every change, and on ControlReady always (a reopened standby session keeps it).
        if (!changed && state != DeviceConnectionState.ControlReady) return;
        TaskCompletionSource previous;
        lock (_gate)
        {
            previous = _stateChanged;
            _stateChanged = NewWake();
        }
        previous.TrySetResult();
    }

    private void SetError(string message, string? resourceKey = null)
    {
        _store.TryUpdate(_identity.DeviceId, s => s with { LastError = new DeviceError(message, CommandStatus.TransportError, _time.GetUtcNow(), resourceKey) });
    }

    private TaskCompletionSource CurrentWake()
    {
        lock (_gate) return _wake;
    }

    private void Wake()
    {
        TaskCompletionSource previous;
        lock (_gate)
        {
            previous = _wake;
            _wake = NewWake();
        }
        previous.TrySetResult();
    }

    private async Task WaitAsync(TaskCompletionSource wake, TimeSpan? delay, CancellationToken ct)
    {
        if (delay is not { } d)
        {
            await Task.WhenAny(wake.Task, _stopped).ConfigureAwait(false);
            return;
        }
        // Cancel the timer once the wait ends, so a wake does not leave it (and its registration on ct) running.
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await Task.WhenAny(wake.Task, _stopped, Task.Delay(d, _time, timer.Token)).ConfigureAwait(false);
        timer.Cancel();
    }

    private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async ValueTask DisposeAsync()
    {
        _link.ConnectionChanged -= OnLinkChanged;
        _link.TransportChanged -= OnTransportChanged;
        _link.LinkDetailsChanged -= OnLinkDetailsChanged;
        _lifetime.Cancel();
        Wake();
        if (_loop is not null)
        {
            try
            {
                await _loop.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("Supervisor loop did not stop within 5 s");
            }
        }
    }
}
