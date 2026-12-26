// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using EncoDeck.Bluetooth.Control;
using EncoDeck.Bluetooth.Discovery;
using EncoDeck.Bluetooth.LeAudio;
using EncoDeck.Bluetooth.Link;
using EncoDeck.Bluetooth.Rfcomm;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Connection;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Oppo.Models;
using EncoDeck.Protocol.Transport;
using EncoDeck.Bluetooth.Usb;
using EncoDeck.Protocol.Brands.Usb;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Bluetooth;

/// <summary>A paired device EncoDeck has a profile for.</summary>
/// <param name="IsDisconnectedByUser">Disconnected in EncoDeck: EncoDeck leaves it alone until connected in EncoDeck again.</param>
/// <param name="IsViaBridge">
/// Connected only through BlueCaster (it streams to them over its own adapter): Connect and Disconnect start and stop
/// BlueCaster's stream to them (<see cref="DeviceManager.BridgeLinks"/>).
/// </param>
/// <param name="HasBridgeProfile">BlueCaster has a connection profile for them, so it can connect them.</param>
public sealed record KnownDevice(DeviceIdentity Identity, IDeviceProfile Profile, bool IsConnected, bool IsActive, bool IsDisconnectedByUser = false,
    bool IsViaBridge = false, bool HasBridgeProfile = false);

/// <summary>The devices the user disconnected in EncoDeck, kept across restarts.</summary>
public interface IUserDisconnectedDevices
{
    bool Contains(string deviceId);

    void Set(string deviceId, bool disconnected);
}

public interface IDeviceManager : IDeviceCommandService, IAdvancedDeviceCommands, IAsyncDisposable
{
    IReadOnlyList<KnownDevice> KnownDevices { get; }

    /// <summary>Raised when the list of known devices or their link state changes.</summary>
    event EventHandler? KnownDevicesChanged;

    /// <summary>Raised when the active device's Bluetooth link comes up (drives the connection popup).</summary>
    event EventHandler<DeviceIdentity>? ActiveDeviceLinkConnected;

    /// <summary>Raised when the active device's case lid opens while connected.</summary>
    event EventHandler<DeviceIdentity>? ActiveDeviceCaseLidOpened;

    void Start();

    Task SelectDeviceAsync(string deviceId, CancellationToken cancellationToken = default);

    /// <summary>Call after the system resumes from sleep: re-validates the control channel.</summary>
    void NotifySystemResumed();

    /// <summary>
    /// Closes the active earbuds' control channel and link watch, waits until their Classic link is down, then opens
    /// them again (control reconnects Classic). Earbuds EncoDeck switches to LE Audio bring their LE links back when
    /// this PC reconnects Classic (Enco X4); a quick reopen while Classic is still up does not. No-op for other devices.
    /// </summary>
    Task ReconnectClassicLinkAsync(ulong address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Disconnects the earbuds from this PC and leaves them alone until <see cref="ConnectDeviceAsync"/>: closes the
    /// control channel and stops keeping their LE links, asks Windows' audio drivers to disconnect, and forces the
    /// Classic link down if it is still up after that. Remembered across restarts. <paramref name="handedOver"/>: the
    /// earbuds are leaving this PC for another device (<see cref="HandOverAsync"/>), so the audio is not closed first.
    /// </summary>
    Task<CommandResult> DisconnectDeviceAsync(string deviceId, bool handedOver = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Has earbuds that keep one device (dual connection off) connect <paramref name="otherDevice"/>, then disconnects
    /// this PC as <see cref="DisconnectDeviceAsync"/> does. Before the command EncoDeck already stops reconnecting control
    /// and keeping the LE links: the earbuds drop this PC before they acknowledge it, and either would bring them back.
    /// A refusal while this PC stays linked undoes that.
    /// </summary>
    Task<CommandResult> HandOverAsync(string deviceId, byte[] otherDevice, CancellationToken cancellationToken = default);

    /// <summary>Undoes <see cref="DisconnectDeviceAsync"/>: makes the device the active one and connects it to this PC again.</summary>
    Task<CommandResult> ConnectDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Composition root of the Bluetooth runtime: watches paired devices, picks the active supported
/// device, runs its <see cref="ControlChannelSupervisor"/>, and routes commands to it.
/// </summary>
public sealed class DeviceManager : IDeviceManager
{
    private readonly PairedDeviceWatcher _watcher;
    private readonly IDeviceProfileRegistry _profiles;
    private readonly IDeviceStateStore _store;
    private readonly IChannelConnector _connector;
    private readonly Func<string?> _preferredDeviceId;
    private readonly Func<bool> _allowExperimental;
    private readonly ReconnectPolicy _policy;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger _logger;
    private readonly IProtocolTrace? _trace;
    private readonly IUserDisconnectedDevices _disconnected;
    private readonly SemaphoreSlim _selectionGate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private ActiveDevice? _active;
    private readonly UsbHeadsetWatcher _usbWatcher = new();
    private DeviceIdentity? _usbIdentity;
    private CancellationTokenSource? _usbStop;
    private Task? _usbPoll;
    private readonly SemaphoreSlim _usbReadGate = new(1, 1);
    private UsbHeadsetSettingsController? _usbSettings;
    private string? _manualSelection;
    // The most recently connected device wins automatic selection over earlier choices.
    private readonly object _connectionGate = new();
    private readonly Dictionary<string, long> _connectedAt = [];
    private readonly LinkAnnouncements _announcements = new();
    private long _sequence;
    private long _selectedAt;
    private bool _startupTracked;
    private long _startedAt;
    private IReadOnlyList<PairedDevice> _bridgeDevices = [];

    /// <summary>How long a command waits for a released control channel to open again.</summary>
    private static readonly TimeSpan ControlReopenTimeout = TimeSpan.FromSeconds(12);

    public DeviceManager(
        IDeviceProfileRegistry profiles,
        IDeviceStateStore store,
        IChannelConnector connector,
        Func<string?> preferredDeviceId,
        Func<bool> allowExperimental,
        ILoggerFactory? loggers = null,
        ReconnectPolicy? policy = null,
        IProtocolTrace? trace = null,
        IUserDisconnectedDevices? disconnected = null)
    {
        _disconnected = disconnected ?? new InMemoryDisconnectedDevices();
        _profiles = profiles;
        _store = store;
        _connector = connector;
        _preferredDeviceId = preferredDeviceId;
        _allowExperimental = allowExperimental;
        _loggers = loggers ?? NullLoggerFactory.Instance;
        _logger = _loggers.CreateLogger<DeviceManager>();
        _policy = policy ?? ReconnectPolicy.Default;
        _trace = trace;
        _watcher = new PairedDeviceWatcher(_loggers.CreateLogger<PairedDeviceWatcher>());
        _watcher.Changed += OnPairedDevicesChanged;
        _usbWatcher.Changed += OnPairedDevicesChanged;
        LeAudioLink.PairingOperationEnded += OnLePairingOperationEnded;
    }

    /// <summary>The active earbuds' bonds changed (LE Audio switch): open them again so the link monitor sees the new bonds.</summary>
    private void OnLePairingOperationEnded(ulong address)
    {
        if (_active?.Identity.Address.Value != address) return;
        _reopenActive = true;
        _ = ReselectAsync(_lifetime.Token);
    }

    private volatile bool _reopenActive;

    public IReadOnlyList<KnownDevice> KnownDevices
    {
        get
        {
            string? activeId = _usbIdentity?.DeviceId ?? _active?.Identity.DeviceId;
            var paired = _watcher.Devices;
            var bridgeOnly = _bridgeDevices.Where(b => !paired.Any(p => p.Identity.Address == b.Identity.Address)).ToList();
            // BlueCaster streams to these: in use whether or not Windows is connected to them, so a stream BlueCaster
            // starts counts as a new connection and EncoDeck turns to those earbuds (their control runs through it).
            var bridgeStreaming = _bridgeDevices.Where(b => b.IsConnected).Select(b => b.Identity.Address).ToHashSet();
            var bridgeKnown = _bridgeDevices.Select(b => b.Identity.Address).ToHashSet();
            return paired.Concat(bridgeOnly).Concat(_usbWatcher.Devices)
                .Select(d => (Device: d, Profile: _profiles.Match(d.Identity)))
                .Where(x => x.Profile is not null)
                // Only the bridge links earbuds Windows never paired: their control channel must be one it can open.
                .Where(x => !bridgeOnly.Contains(x.Device) || IsBridgeable(x.Profile!))
                // A USB endpoint name can also contain a Bluetooth model name; never open Bluetooth control for it.
                .Where(x => x.Device.Identity.Transport != DeviceTransport.Usb || x.Profile is UsbHeadsetProfile)
                // The read-only generic profile matches by name ("OPPO …"), which also hits phones and
                // watches; only accept it for audio devices. Exact model profiles are trusted as-is.
                .Where(x => !IsGeneric(x.Profile!) || x.Device.IsAudioDevice)
                .Select(x =>
                {
                    bool bluetooth = x.Device.Identity.Transport == DeviceTransport.Bluetooth;
                    bool windows = x.Device.IsConnected && !bridgeOnly.Contains(x.Device);
                    bool viaBridge = !windows && IsBridgeable(x.Profile!) && bridgeStreaming.Contains(x.Device.Identity.Address);
                    return new KnownDevice(x.Device.Identity, x.Profile!, windows || viaBridge, x.Device.Identity.DeviceId == activeId,
                        bluetooth && _disconnected.Contains(x.Device.Identity.DeviceId), viaBridge,
                        bluetooth && IsBridgeable(x.Profile!) && bridgeKnown.Contains(x.Device.Identity.Address));
                })
                .ToList();
        }
    }

    public event EventHandler? KnownDevicesChanged;

    /// <summary>
    /// Opens control channels through BlueCaster, for earbuds only the bridge is linked to; null without
    /// one. Read when a device is selected.
    /// </summary>
    public IChannelConnector? BridgeConnector { get; set; }

    /// <summary>Connects and disconnects earbuds through BlueCaster; null without it.</summary>
    public IBridgeLinkControl? BridgeLinks { get; set; }

    // Earbuds last connected through BlueCaster (this session): Connect brings them back the same way.
    private readonly HashSet<ulong> _lastViaBridge = [];

    /// <summary>
    /// Earbuds BlueCaster has connection profiles for, connected while it streams to them. Those Windows has
    /// not paired (paired with the bridge's own adapter alone) are listed as devices of their own, with ids that are
    /// not Windows': nothing opens them through Windows.
    /// </summary>
    public void SetBridgeDevices(IReadOnlyList<PairedDevice> devices)
    {
        if (devices.SequenceEqual(_bridgeDevices)) return;
        _bridgeDevices = devices;
        lock (_lastViaBridge)
            foreach (var streaming in devices.Where(d => d.IsConnected)) _lastViaBridge.Add(streaming.Identity.Address.Value);
        OnPairedDevicesChanged(this, EventArgs.Empty);
    }

    public event EventHandler<DeviceIdentity>? ActiveDeviceLinkConnected;

    public event EventHandler<DeviceIdentity>? ActiveDeviceCaseLidOpened;

    public void Start() { _startedAt = Environment.TickCount64; _watcher.Start(); _usbWatcher.Start(); }

    public async Task SelectDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        _manualSelection = deviceId;
        lock (_connectionGate) _selectedAt = ++_sequence;
        await ReselectAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ReconnectClassicLinkAsync(ulong address, CancellationToken cancellationToken = default)
    {
        await _selectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_active is not { } active || active.Identity.Address.Value != address) return;
            _active = null;
            await active.DisposeAsync().ConfigureAwait(false);
            // Windows lets an idle Classic link go a second or two after its last channel closes.
            using var classic = await Windows.Devices.Bluetooth.BluetoothDevice.FromBluetoothAddressAsync(address).AsTask(cancellationToken).ConfigureAwait(false);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (classic?.ConnectionStatus == Windows.Devices.Bluetooth.BluetoothConnectionStatus.Connected && waited.Elapsed < TimeSpan.FromSeconds(15))
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Classic link {State} after {Ms} ms; opening the earbuds again",
                classic?.ConnectionStatus.ToString() ?? "unknown", waited.ElapsedMilliseconds);
        }
        finally { _selectionGate.Release(); }
        await ReselectAsync(cancellationToken).ConfigureAwait(false);
    }

    public void NotifySystemResumed()
    {
        // Sockets opened before sleep are often dead without an error; force a clean reconnect.
        if (_active?.Supervisor is { ReleasesWhenIdle: false } supervisor)
            supervisor.RequestReconnect();
        PageIfStranded();
    }

    /// <summary>
    /// Earbuds EncoDeck switches to LE Audio drop their LE links whenever this PC's Classic link ends, and with neither
    /// link up they wait to be paged (Enco X4). Page them once at the moments they are likely in use; never periodically,
    /// so earbuds in the case or with a phone are left alone.
    /// </summary>
    private void PageIfStranded()
    {
        if (_active is { Link: { IsConnected: false, IsLeAudioBonded: true }, Supervisor: { } supervisor } active
            && _profiles.Match(active.Identity) is OppoDeviceProfile { Definition.SupportsLeAudioPairing: true })
            supervisor.RequestPage();
    }

    private void OnPairedDevicesChanged(object? sender, EventArgs e)
    {
        TrackConnections();
        KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
        // Wait for Bluetooth enumeration so a USB receiver found first does not briefly take over.
        if (!_watcher.IsEnumerated) return;
        _ = ReselectAsync(_lifetime.Token);
    }

    private void TrackConnections()
    {
        lock (_connectionGate)
        {
            // Snapshot under the gate: the Bluetooth and USB watchers raise Changed on different
            // threads, and an older snapshot applied after a newer one would corrupt _connectedAt.
            var connected = KnownDevices.Where(d => d.IsConnected).Select(d => d.Identity.DeviceId).ToHashSet();
            _announcements.RetainConnected(connected);
            // Devices already connected at startup are not newer than the saved preference.
            bool startup = !_startupTracked;
            // A USB watcher that never completes must not keep newer connections from winning.
            _startupTracked |= _watcher.IsEnumerated && (_usbWatcher.IsEnumerated || Environment.TickCount64 - _startedAt > 10_000);
            foreach (var id in _connectedAt.Keys.Where(id => !connected.Contains(id)).ToList()) _connectedAt.Remove(id);
            foreach (var id in connected) _connectedAt.TryAdd(id, startup ? 0 : ++_sequence);
        }
    }

    private KnownDevice? NewestConnection(IReadOnlyList<KnownDevice> candidates)
    {
        lock (_connectionGate)
        {
            return candidates
                .Select(c => (Device: c, At: c.IsConnected && _connectedAt.TryGetValue(c.Identity.DeviceId, out long at) ? at : 0))
                .Where(x => x.At > _selectedAt)
                .OrderByDescending(x => x.At).Select(x => x.Device).FirstOrDefault();
        }
    }

    private async Task ReselectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _selectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            var candidates = KnownDevices;
            string? preferred = _manualSelection ?? _preferredDeviceId();
            var choice = NewestConnection(candidates)
                ?? candidates.FirstOrDefault(c => c.Identity.DeviceId == preferred)
                // Without a newer connection, a USB receiver (always "connected" even with the
                // headset off) yields to connected Bluetooth devices; the user can still pick it manually.
                ?? candidates.Where(c => c.IsConnected).OrderBy(c => c.Identity.Transport == DeviceTransport.Usb)
                    .ThenByDescending(c => c.Profile.MatchScore(c.Identity)).FirstOrDefault()
                ?? candidates.FirstOrDefault(c => c.Identity.DeviceId == _active?.Identity.DeviceId)
                ?? candidates.OrderByDescending(c => c.Profile.MatchScore(c.Identity)).FirstOrDefault();

            bool reopen = _reopenActive;
            _reopenActive = false;
            if (choice?.Identity.DeviceId == (_usbIdentity?.DeviceId ?? _active?.Identity.DeviceId)
                // Windows had no radio for it: open it again (the radio may be back) unless the bridge carries it now.
                && _active is not { WindowsUnavailable: true, BridgeOnly: false, Link.IsConnected: false } && !reopen) return;

            await StopUsbAsync().ConfigureAwait(false);

            if (_active is { } old)
            {
                _active = null;
                await old.DisposeAsync().ConfigureAwait(false);
            }

            if (choice is null)
            {
                _store.Reset(DeviceState.Empty);
                return;
            }

            if (choice.Identity.Transport == DeviceTransport.Usb && choice.Profile is UsbHeadsetProfile usb)
            {
                _logger.LogInformation("Active USB device: {Model}", usb.ModelId);
                _usbIdentity = choice.Identity;
                _usbStop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _store.Reset(DeviceState.Empty with { Device = choice.Identity, Profile = usb, Connection = DeviceConnectionState.UsbReceiverConnected });
                _store.TryUpdate(choice.Identity.DeviceId, s => s with { Battery = BatteryStatus.Unknown });
                await RefreshUsbAsync(_usbStop.Token).ConfigureAwait(false);
                _usbPoll = PollUsbAsync(_usbStop.Token);
                KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            _logger.LogInformation("Active device: {Device} ({Model})", choice.Identity, choice.Profile.ModelId);
            _store.Reset(DeviceState.Empty with
            {
                Device = choice.Identity,
                Profile = choice.Profile,
                Connection = choice.IsConnected ? DeviceConnectionState.AudioConnected : DeviceConnectionState.PairedNotConnected,
            });
            // The device cache has now restored what these earbuds reported last time: show the
            // same model and settings as then, before the control channel even opens.
            var profile = choice.Profile;
            if (profile is IControllableProfile matched)
            {
                var remembered = matched.Remember(_store.Current);
                if (!ReferenceEquals(remembered, matched))
                {
                    profile = remembered;
                    _store.TryUpdate(choice.Identity.DeviceId, s => s with { Profile = remembered });
                }
            }

            if (choice.Identity.Transport == DeviceTransport.Bluetooth && _disconnected.Contains(choice.Identity.DeviceId))
            {
                _store.TryUpdate(choice.Identity.DeviceId, s => s with { Connection = DeviceConnectionState.DisconnectedByUser });
                if (BridgeConnector is { } carrier && profile is IControllableProfile viaBridge && IsBridgeable(profile))
                {
                    // Nothing touches Windows or pages the earbuds: the control channel only follows BlueCaster's own link,
                    // which the user made in BlueCaster (issue 16: EncoDeck stayed silent while BlueCaster streamed).
                    _logger.LogInformation("{Device} was disconnected in EncoDeck: leaving it alone, except through BlueCaster", choice.Identity);
                    var bridgedOnly = new BridgedLinkState(new NoWindowsLink(), _store, choice.Identity.DeviceId);
                    var viaConnector = new BridgeRoutingConnector(new NoWindowsConnector(), carrier, bridgedOnly);
                    var idle = new ControlChannelSupervisor(choice.Identity, viaBridge, bridgedOnly, viaConnector, _store, _policy, _allowExperimental, _loggers, trace: _trace,
                        idleState: DeviceConnectionState.DisconnectedByUser);
                    _active = new ActiveDevice(choice.Identity, bridgedOnly, idle);
                    idle.Start();
                }
                else
                {
                    // No control channel, no LE links kept, no paging: nothing of EncoDeck's holds or brings back the link.
                    _logger.LogInformation("{Device} was disconnected in EncoDeck: leaving it alone", choice.Identity);
                    _active = new ActiveDevice(choice.Identity, new NoWindowsLink(), null);
                }
                KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            ILinkStateSource? link;
            bool bridgeable = BridgeConnector is not null && IsBridgeable(profile);
            // Paired with BlueCaster alone: Windows does not know the device.
            bool bridgeOnly = _bridgeDevices.Any(d => d.Identity.DeviceId == choice.Identity.DeviceId);
            try
            {
                link = bridgeOnly ? null : await BluetoothLinkMonitor.CreateAsync(
                    choice.Identity.DeviceId,
                    profile.Form == DeviceForm.Headphones,
                    profile.ManagesLeAudioLink,
                    cancellationToken).ConfigureAwait(false);
            }
            // 0x800710DF (device not ready): Windows has no Bluetooth radio left, typically because A2DP Windows
            // Bridge took the only adapter over (WinUSB). The bridge's own link is then the only way to the earbuds.
            catch (COMException ex) when (bridgeable)
            {
                _logger.LogWarning("Windows cannot open {Device} (0x{HResult:X8}): control only through BlueCaster", choice.Identity, ex.HResult);
                link = null;
            }
            bool windowsUnavailable = link is null && bridgeable;
            if (windowsUnavailable) link = new NoWindowsLink();
            if (link is null)
            {
                _logger.LogWarning("Could not open {Device} for link monitoring", choice.Identity);
                _store.TryUpdate(choice.Identity.DeviceId, s => s with { Connection = DeviceConnectionState.ControlUnavailable, LastError = new DeviceError("Windows could not open the Bluetooth device.", CommandStatus.TransportError, DateTimeOffset.UtcNow) });
                return;
            }

            if (profile is not IControllableProfile controllable)
            {
                link.Dispose();
                return;
            }

            // While BlueCaster alone streams to the earbuds, their control channel runs through it.
            ILinkStateSource supervised = link;
            var connector = _connector;
            if (BridgeConnector is { } bridge && controllable.ControlServiceUuids.Any(RfcommChannelConnector.IsRfcommService))
            {
                var bridged = new BridgedLinkState(link, _store, choice.Identity.DeviceId);
                supervised = bridged;
                connector = new BridgeRoutingConnector(_connector, bridge, bridged);
            }
            var supervisor = new ControlChannelSupervisor(choice.Identity, controllable, supervised, connector, _store, _policy, _allowExperimental, _loggers, trace: _trace);
            var identity = choice.Identity;
            void AnnounceConnection(bool initial)
            {
                lock (_connectionGate)
                {
                    if (_active?.Supervisor != supervisor || !supervised.IsConnected
                        || !_announcements.ShouldAnnounce(identity.DeviceId, initial)) return;
                }
                ActiveDeviceLinkConnected?.Invoke(this, identity);
            }
            supervisor.LinkConnected += (_, _) => AnnounceConnection(initial: false);
            supervisor.CaseLidOpened += (_, _) => ActiveDeviceCaseLidOpened?.Invoke(this, identity);
            _active = new ActiveDevice(identity, supervised, supervisor, windowsUnavailable, bridgeOnly);
            supervisor.Start();
            // Windows can finish connecting before the active device's monitor is installed.
            // Cover that gap (including launch) without treating a control retry as a new link.
            AnnounceConnection(initial: true);
            PageIfStranded();
            KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Device selection failed");
        }
        finally
        {
            _selectionGate.Release();
        }
    }

    private static bool IsGeneric(IDeviceProfile profile) => profile is IControllableProfile { IsGeneric: true };

    private static bool IsBridgeable(IDeviceProfile profile) =>
        profile is IControllableProfile { ControlServiceUuids: var uuids } && uuids.Any(RfcommChannelConnector.IsRfcommService);

    public Task<CommandResult> SetNoiseControlAsync(NoiseControlState target, CancellationToken cancellationToken = default) =>
        WithController(c => c.SetNoiseControlAsync(target, cancellationToken), cancellationToken);

    public Task<CommandResult> SetEqualizerPresetAsync(string presetId, CancellationToken cancellationToken = default) =>
        _usbSettings is { } usb ? usb.SetEqualizerPresetAsync(presetId, cancellationToken) :
        WithController(c => c.SetEqualizerPresetAsync(presetId, cancellationToken), cancellationToken);

    public Task<CommandResult> SetEqualizerBandsAsync(IReadOnlyList<int> bands, CancellationToken cancellationToken = default) =>
        WithController(c => c.SetEqualizerBandsAsync(bands, cancellationToken), cancellationToken);

    public Task<CommandResult> SetToggleAsync(DeviceToggle toggle, bool enabled, CancellationToken cancellationToken = default) =>
        _usbSettings is { } usb ? usb.SetToggleAsync(toggle, enabled, cancellationToken) :
        WithController(c => c.SetToggleAsync(toggle, enabled, cancellationToken), cancellationToken);

    public Task<CommandResult> RefreshAsync(CancellationToken cancellationToken = default) =>
        _usbIdentity is not null ? RefreshUsbAsync(cancellationToken, forceSettings: true) : WithController(c => c.RefreshAsync(cancellationToken), cancellationToken);

    /// <summary>
    /// Runs a command on the active controller. Earbuds whose control channel is released while idle (Xiaomi) get it
    /// opened again first, and kept open until the command ends.
    /// </summary>
    private Task<CommandResult> WithController(Func<IDeviceController, Task<CommandResult>> action, CancellationToken cancellationToken = default)
    {
        if (_active?.Supervisor is not { } supervisor) return Task.FromResult(CommandResult.NotConnected);
        if (!supervisor.ReleasesWhenIdle)
            return supervisor.Controller is { } c ? action(c) : Task.FromResult(CommandResult.NotConnected);
        return WithReopenedControllerAsync(supervisor, action, cancellationToken);
    }

    private static async Task<CommandResult> WithReopenedControllerAsync(ControlChannelSupervisor supervisor, Func<IDeviceController, Task<CommandResult>> action, CancellationToken cancellationToken)
    {
        using var lease = supervisor.AcquireLease();
        var controller = supervisor.Controller ?? await supervisor.WaitForControllerAsync(ControlReopenTimeout, cancellationToken).ConfigureAwait(false);
        return controller is null ? CommandResult.NotConnected : await action(controller).ConfigureAwait(false);
    }

    public Task<CommandResult> SetSpatialAudioAsync(SpatialAudioMode mode, CancellationToken cancellationToken = default) => WithController(c => c.SetSpatialAudioAsync(mode, cancellationToken));

    public Task<CommandResult> SetLeBrSwitchAsync(bool enabled, CancellationToken cancellationToken = default) => WithController(c => c.SetLeBrSwitchAsync(enabled, cancellationToken));

    public Task<CommandResult> ReportLeAudioTransportAsync(CancellationToken cancellationToken = default) => WithController(c => c.ReportLeAudioTransportAsync(cancellationToken));

    public Task<CommandResult> SetGameSoundAsync(int type, CancellationToken cancellationToken = default) => WithController(c => c.SetGameSoundAsync(type, cancellationToken));

    public Task<CommandResult> RefreshGameModeAsync(CancellationToken cancellationToken = default) => WithController(c => c.RefreshGameModeAsync(cancellationToken));

    public Task<CommandResult> SetPromptVolumeAsync(int level, CancellationToken cancellationToken = default) => WithController(c => c.SetPromptVolumeAsync(level, cancellationToken));

    public Task<CommandResult> SetGainAsync(int level, CancellationToken cancellationToken = default) => WithController(c => c.SetGainAsync(level, cancellationToken));

    public Task<CommandResult> SetBassEngineLevelAsync(int level, CancellationToken cancellationToken = default) => WithController(c => c.SetBassEngineLevelAsync(level, cancellationToken));

    public Task<CommandResult> SetKeyFunctionAsync(KeyFunction assignment, CancellationToken cancellationToken = default) => WithController(c => c.SetKeyFunctionAsync(assignment, cancellationToken));

    public Task<CommandResult> SetNoiseCycleAsync(EarSide side, uint modeMask, CancellationToken cancellationToken = default) => WithController(c => c.SetNoiseCycleAsync(side, modeMask, cancellationToken));

    public Task<CommandResult> SetHeadMotionTypeAsync(int type, CancellationToken cancellationToken = default) => WithController(c => c.SetHeadMotionTypeAsync(type, cancellationToken));
    public Task<CommandResult> CalibrateSpineAsync(CancellationToken cancellationToken = default) => WithController(c => c.CalibrateSpineAsync(cancellationToken));
    public Task<CommandResult> ReadSpineHistoryAsync(CancellationToken cancellationToken = default) => WithController(c => c.ReadSpineHistoryAsync(cancellationToken));

    public Task<CommandResult> FindEarbudsAsync(bool ring, CancellationToken cancellationToken = default) => WithController(c => c.FindEarbudsAsync(ring, cancellationToken));

    public Task<CommandResult> RunFitTestAsync(CancellationToken cancellationToken = default) => WithController(c => c.RunFitTestAsync(cancellationToken));

    public Task<CommandResult> MultiConnectAsync(MultiConnectOperation operation, byte[] address, CancellationToken cancellationToken = default) => WithController(c => c.MultiConnectAsync(operation, address, cancellationToken));

    public Task<CommandResult> SetPreferredDeviceAsync(byte[]? address, CancellationToken cancellationToken = default) => WithController(c => c.SetPreferredDeviceAsync(address, cancellationToken));

    public Task<CommandResult> SelectCustomEqualizerAsync(int id, CancellationToken cancellationToken = default) =>
        _usbSettings is { } usb ? usb.SelectCustomEqualizerAsync(id, cancellationToken) : WithController(c => c.SelectCustomEqualizerAsync(id, cancellationToken));

    public Task<CommandResult> SaveCustomEqualizerAsync(CustomEqualizer preset, CancellationToken cancellationToken = default) =>
        _usbSettings is { } usb ? usb.SaveCustomEqualizerAsync(preset, cancellationToken) : WithController(c => c.SaveCustomEqualizerAsync(preset, cancellationToken));


    public Task<CommandResult> AddCustomEqualizerAsync(CancellationToken cancellationToken = default) => WithController(c => c.AddCustomEqualizerAsync(cancellationToken));

    public Task<CommandResult> DeleteCustomEqualizerAsync(int id, CancellationToken cancellationToken = default) => WithController(c => c.DeleteCustomEqualizerAsync(id, cancellationToken));

    public Task<CommandResult> SetOptionAsync(string id, int value, CancellationToken cancellationToken = default) =>
        _usbSettings is { } usb ? usb.SetOptionAsync(id, value, cancellationToken) : WithController(c => c.SetOptionAsync(id, value, cancellationToken));

    public Task<CommandResult> FactoryResetAsync(CancellationToken cancellationToken = default) => WithController(c => c.FactoryResetAsync(cancellationToken));

    public Task<CommandResult> ReconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_usbIdentity is not null) return RefreshUsbAsync(cancellationToken, forceSettings: true);
        if (_active?.Supervisor is not { } supervisor) return Task.FromResult(CommandResult.NotConnected);
        supervisor.RequestReconnect();
        PageIfStranded();
        return Task.FromResult(CommandResult.Ok);
    }

    public async Task<CommandResult> DisconnectDeviceAsync(string deviceId, bool handedOver = false, CancellationToken cancellationToken = default)
    {
        if (KnownDevices.FirstOrDefault(d => d.Identity.DeviceId == deviceId) is not { Identity.Transport: DeviceTransport.Bluetooth } device)
            return CommandResult.NotConnected;
        if (device.IsViaBridge && !handedOver && BridgeLinks is null) return CommandResult.Unsupported("Connected through BlueCaster.");
        _logger.LogInformation("Disconnecting {Device} at the user's request{HandedOver}{ViaBridge}", device.Identity,
            handedOver ? " (handed over to another device)" : "", device.IsViaBridge ? " (through BlueCaster)" : "");
        ulong address = device.Identity.Address.Value;
        // BlueCaster streaming to them (alone, or next to Windows' link): its stream ends first, as Windows' audio does.
        if (!handedOver && BridgeLinks is { } bridge && _bridgeDevices.Any(b => b.IsConnected && b.Identity.Address.Value == address))
        {
            var stopped = await bridge.DisconnectAsync(device.Identity.Address, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("BlueCaster stream stop: {Result}", stopped);
            if (!stopped.IsSuccess) return stopped;
            lock (_lastViaBridge) _lastViaBridge.Add(address);
        }
        // Audio first: closing control drops the Classic link, LE Audio earbuds drop their LE links with it (Enco X4), and
        // an LE link dropped mid-stream can leave Windows' LE Audio output unusable until Bluetooth restarts. Earbuds
        // handed over to another device are dropping this PC anyway, and waiting would let control reconnect them.
        if (!handedOver && !device.IsViaBridge)
        {
            var endpoints = await AudioEndpointIdsAsync(address, cancellationToken).ConfigureAwait(false);
            var results = await Task.Run(() => BluetoothAudioLink.Send(endpoints, BluetoothAudioLinkRequest.Disconnect), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Audio disconnect requests: {Results}", Describe(results));
            if (results.Any(r => r.IsSuccess)) await Task.Delay(AudioReleaseGrace, cancellationToken).ConfigureAwait(false);
        }

        _disconnected.Set(deviceId, true);
        await _selectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Closes the control channel and the LE links' MaintainConnection; reopened below without either.
            if (_active is { } active && active.Identity.DeviceId == deviceId)
            {
                _active = null;
                await active.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally { _selectionGate.Release(); }
        await ReselectAsync(cancellationToken).ConfigureAwait(false);
        KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
        // Windows was not connected to them: nothing of its to release.
        if (device.IsViaBridge && !handedOver) return CommandResult.Ok;
        return await ReleaseClassicLinkAsync(device.Identity, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CommandResult> HandOverAsync(string deviceId, byte[] otherDevice, CancellationToken cancellationToken = default)
    {
        if (_active is not { Supervisor: { Controller: { } controller } supervisor } active || active.Identity.DeviceId != deviceId)
            return CommandResult.NotConnected;
        _logger.LogInformation("Handing {Device} over to another device", active.Identity);
        _disconnected.Set(deviceId, true);
        supervisor.HoldReconnects();
        active.Link.ReleaseMaintainedLinks();
        var result = await controller.MultiConnectAsync(MultiConnectOperation.Connect, otherDevice, cancellationToken).ConfigureAwait(false);
        // The earbuds often drop this PC before their acknowledgement arrives: the session closing is the answer then.
        bool leaving = result.IsSuccess || result.Status is CommandStatus.NotConnected or CommandStatus.TransportError || !active.Link.IsConnected;
        _logger.LogInformation("Hand-over command: {Result}; the earbuds are {State}", result, leaving ? "leaving" : "staying");
        if (!leaving)
        {
            // Refused while still linked: nothing changed, so EncoDeck opens them as before.
            _disconnected.Set(deviceId, false);
            _reopenActive = true;
            await ReselectAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        await DisconnectDeviceAsync(deviceId, handedOver: true, cancellationToken).ConfigureAwait(false);
        return CommandResult.Ok;
    }

    public async Task<CommandResult> ConnectDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        if (KnownDevices.FirstOrDefault(d => d.Identity.DeviceId == deviceId) is not { Identity.Transport: DeviceTransport.Bluetooth } device)
            return CommandResult.NotConnected;
        // BlueCaster carries them: Windows paging them would compete with its link.
        if (device.IsViaBridge && BridgeLinks is null) return CommandResult.Unsupported("Connected through BlueCaster.");
        bool viaBridge = await ConnectsThroughBridgeAsync(device).ConfigureAwait(false);
        _logger.LogInformation("Connecting {Device} at the user's request{ViaBridge}", device.Identity, viaBridge ? " through BlueCaster" : "");
        _disconnected.Set(deviceId, false);
        _reopenActive = true;
        await SelectDeviceAsync(deviceId, cancellationToken).ConfigureAwait(false);
        if (viaBridge)
        {
            // Already streaming: control follows that link. Otherwise BlueCaster connects them over its own adapter (Windows
            // paging them would compete with that link); the control channel follows once it streams.
            var started = device.IsViaBridge ? CommandResult.Ok : await BridgeLinks!.ConnectAsync(device.Identity.Address, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("BlueCaster connect: {Result}", started);
            KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
            return started;
        }
        lock (_lastViaBridge) _lastViaBridge.Remove(device.Identity.Address.Value);
        // Opening Classic control pages the earbuds (it is what brings an Enco X4 back, LE links included); the audio
        // drivers connect the Classic audio profiles. LE links come back through the link monitor's MaintainConnection.
        if (_active is { Supervisor: { } supervisor } active && active.Identity.DeviceId == deviceId) supervisor.RequestPage();
        var endpoints = await AudioEndpointIdsAsync(device.Identity.Address.Value, cancellationToken).ConfigureAwait(false);
        var results = await Task.Run(() => BluetoothAudioLink.Send(endpoints, BluetoothAudioLinkRequest.Connect), cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Audio connect requests: {Results}", Describe(results));
        KnownDevicesChanged?.Invoke(this, EventArgs.Empty);
        return CommandResult.Ok;
    }

    /// <summary>
    /// Whether Connect goes through BlueCaster: it has a connection profile for the earbuds, and they are paired with its
    /// adapter alone, already stream through it, were last connected through it, or Windows has no Bluetooth adapter left
    /// (BlueCaster took the only one over).
    /// </summary>
    private async Task<bool> ConnectsThroughBridgeAsync(KnownDevice device)
    {
        if (BridgeLinks is null || !device.HasBridgeProfile) return false;
        if (device.IsViaBridge || _bridgeDevices.Any(d => d.Identity.DeviceId == device.Identity.DeviceId)) return true;
        lock (_lastViaBridge)
            if (_lastViaBridge.Contains(device.Identity.Address.Value)) return true;
        try { return await Windows.Devices.Bluetooth.BluetoothAdapter.GetDefaultAsync().AsTask().ConfigureAwait(false) is null; }
        catch (COMException) { return true; }
    }

    /// <summary>
    /// With the audio profiles and control closed, Windows ends the Classic link by itself; if it is still up a few
    /// seconds later (another profile or app holds it), it is forced down.
    /// </summary>
    private async Task<CommandResult> ReleaseClassicLinkAsync(DeviceIdentity identity, CancellationToken cancellationToken)
    {
        ulong address = identity.Address.Value;
        if (LeAudioOnlyDevices.Find(identity.DeviceId) is not null) return CommandResult.Ok;

        Windows.Devices.Bluetooth.BluetoothDevice? classic = null;
        try
        {
            classic = await Windows.Devices.Bluetooth.BluetoothDevice.FromBluetoothAddressAsync(address).AsTask(cancellationToken).ConfigureAwait(false);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (classic?.ConnectionStatus == Windows.Devices.Bluetooth.BluetoothConnectionStatus.Connected && waited.Elapsed < ClassicReleaseGrace)
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            if (classic?.ConnectionStatus != Windows.Devices.Bluetooth.BluetoothConnectionStatus.Connected)
            {
                _logger.LogInformation("Classic link down after {Ms} ms", waited.ElapsedMilliseconds);
                return CommandResult.Ok;
            }
            int error = BluetoothAudioLink.DisconnectLink(address);
            _logger.LogInformation("Classic link still up after {Ms} ms; forced disconnect: {Error}", waited.ElapsedMilliseconds, error);
            return error == 0 ? CommandResult.Ok : new CommandResult(CommandStatus.TransportError, $"Bluetooth disconnect failed ({error}).");
        }
        catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException or COMException)
        {
            _logger.LogWarning("Could not check the Classic link: 0x{HResult:X8}", ex.HResult);
            return CommandResult.Ok;
        }
        finally { classic?.Dispose(); }
    }

    /// <summary>Windows lets an idle Classic link go a second or two after its last channel closes.</summary>
    private static readonly TimeSpan ClassicReleaseGrace = TimeSpan.FromSeconds(5);

    /// <summary>The LE Audio endpoints went inactive about 0.8 s after the disconnect request (Enco X4).</summary>
    private static readonly TimeSpan AudioReleaseGrace = TimeSpan.FromSeconds(1.5);

    private static async Task<List<string>> AudioEndpointIdsAsync(ulong address, CancellationToken cancellationToken)
    {
        var platform = new WindowsAudioEndpointPlatform();
        var render = await platform.GetRenderEndpointsAsync(cancellationToken).ConfigureAwait(false);
        var capture = await platform.GetCaptureEndpointsAsync(cancellationToken).ConfigureAwait(false);
        return render.Concat(capture).Where(e => e.BelongsTo(address))
            .Select(e => WindowsAudioEndpointPlatform.ToMmDeviceId(e.InstanceId)).ToList();
    }

    private static string Describe(IReadOnlyList<BluetoothAudioLinkResult> results) => results.Count == 0
        ? "no audio driver"
        : string.Join(", ", results.Select(r => $"0x{r.HResult:X8}"));

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        LeAudioLink.PairingOperationEnded -= OnLePairingOperationEnded;
        _watcher.Changed -= OnPairedDevicesChanged;
        _watcher.Dispose();
        _usbWatcher.Changed -= OnPairedDevicesChanged;
        _usbWatcher.Dispose();
        await _selectionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopUsbAsync().ConfigureAwait(false);
            if (_active is { } active)
            {
                _active = null;
                await active.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _selectionGate.Release();
        }
    }

    private async Task StopUsbAsync()
    {
        _usbIdentity = null;
        // Queued settings writes see the headset as gone and send nothing.
        _usbSettings?.Clear();
        _usbSettings = null;
        if (_usbStop is null) return;
        await _usbStop.CancelAsync().ConfigureAwait(false);
        if (_usbPoll is not null) await _usbPoll.ConfigureAwait(false);
        _usbStop.Dispose(); _usbStop = null; _usbPoll = null;
    }

    private async Task<CommandResult> RefreshUsbAsync(CancellationToken ct, bool forceSettings = false)
    {
        var identity = _usbIdentity;
        if (identity is null || _usbWatcher.Container(identity.DeviceId) is not { } container) return CommandResult.NotConnected;
        void ClearBattery()
        {
            _usbSettings?.Clear();
            _store.TryUpdate(identity.DeviceId, s => s with
            {
                Connection = DeviceConnectionState.UsbReceiverConnected,
                Profile = s.Profile is UsbHeadsetProfile profile ? profile.WithBattery(false) : s.Profile,
                Battery = BatteryStatus.Unknown,
                LastResponseAt = null,
            });
        }
        await _usbReadGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
            bounded.CancelAfter(TimeSpan.FromSeconds(8));
            var status = await UsbHidBattery.ReadStatusAsync(container, bounded.Token, _logger).ConfigureAwait(false);
            _logger.LogInformation("USB headset status: battery={Battery}, cable={Cable}, radio={Radio}", status.Level, status.IsCharging, status.IsConnected);
            int? level = status.Level;
            _store.TryUpdate(identity.DeviceId, s => s with
            {
                Connection = status.IsConnected == true ? DeviceConnectionState.UsbHeadsetConnected : DeviceConnectionState.UsbReceiverConnected,
                Profile = s.Profile is UsbHeadsetProfile profile ? profile.WithBattery(level.HasValue) : s.Profile,
                Battery = level.HasValue || status.IsCharging.HasValue ? new(Observed.From(new BatteryReading(level, status.IsCharging), DateTimeOffset.UtcNow, StateSource.QueryResponse), null, null) : BatteryStatus.Unknown,
                LastResponseAt = level.HasValue || status.IsConnected.HasValue ? DateTimeOffset.UtcNow : null,
            });
            // Barracuda X 1532:0550 only: its settings are read in their own session, still under the battery
            // gate, once the headset has just answered over the radio link. Other receivers never get here.
            if (status.Product == RazerPaSettings.BarracudaX && _usbStop is { } stop) _usbSettings ??= CreateUsbSettings(identity.DeviceId, container, stop.Token);
            if (_usbSettings is { } settings)
                await settings.SyncAsync(status.Product == RazerPaSettings.BarracudaX && status.IsConnected == true && level.HasValue, forceSettings, ct).ConfigureAwait(false);
            return level.HasValue ? CommandResult.Ok : CommandResult.Unsupported("No valid battery reply from a documented receiver query or standard HID percentage report.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_lifetime.IsCancellationRequested)
        { ClearBattery(); return new(CommandStatus.Timeout, "USB battery read timed out."); }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            ClearBattery();
            _logger.LogWarning("USB battery read failed: 0x{HResult:X8}", ex.HResult);
            return new(CommandStatus.TransportError, "USB battery access is unavailable.");
        }
        finally { _usbReadGate.Release(); }
    }

    private UsbHeadsetSettingsController CreateUsbSettings(string deviceId, Guid container, CancellationToken stop)
    {
        // Each session opens and closes its own HID handle, bounded like the battery read.
        async Task<T> Bounded<T>(Func<CancellationToken, Task<T>> action, CancellationToken token)
        {
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token, stop, _lifetime.Token);
            bounded.CancelAfter(TimeSpan.FromSeconds(12));
            return await action(bounded.Token).ConfigureAwait(false);
        }
        return new UsbHeadsetSettingsController(deviceId, _store, _usbReadGate,
            (settings, token) => Bounded(t => UsbHeadsetSettings.ReadAsync(container, RazerPaSettings.BarracudaX, settings, t), token),
            (setting, values, token) => Bounded(t => UsbHeadsetSettings.WriteAsync(container, RazerPaSettings.BarracudaX, setting, values, t), token),
            _logger);
    }

    private async Task PollUsbAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false)) await RefreshUsbAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _logger.LogWarning(ex, "USB monitoring stopped"); }
    }

    /// <param name="WindowsUnavailable">Windows could not open the device (no radio): only the bridge can link it.</param>
    /// <param name="BridgeOnly">Paired with BlueCaster alone: Windows does not know it, opening it again changes nothing.</param>
    /// <param name="Supervisor">Null while the device is disconnected in EncoDeck.</param>
    private sealed record ActiveDevice(DeviceIdentity Identity, ILinkStateSource Link, ControlChannelSupervisor? Supervisor, bool WindowsUnavailable = false, bool BridgeOnly = false) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (Supervisor is not null) await Supervisor.DisposeAsync().ConfigureAwait(false);
            Link.Dispose();
        }
    }

    private sealed class InMemoryDisconnectedDevices : IUserDisconnectedDevices
    {
        private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);

        public bool Contains(string deviceId) { lock (_ids) return _ids.Contains(deviceId); }

        public void Set(string deviceId, bool disconnected) { lock (_ids) { if (disconnected) _ids.Add(deviceId); else _ids.Remove(deviceId); } }
    }
}
