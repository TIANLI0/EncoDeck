// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EncoDeck.App.Services;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Configuration;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.Resources;
using EncoDeck.Core.State;
using EncoDeck.Platform.Settings;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Brands.EarFun;
using EncoDeck.Protocol.Brands.Usb;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Oppo.Models;
using Microsoft.UI.Dispatching;

namespace EncoDeck.App.ViewModels;

/// <summary>A selectable noise-control level (e.g. "Deep").</summary>
public sealed partial class NoiseLevelViewModel(string id, string label, string? shortLabel = null) : ObservableObject
{
    /// <summary>Above this many levels a row shows numbers only (the full name stays the tooltip).</summary>
    public const int ManyLevels = 10;

    public string Id { get; } = id;
    public string Label { get; } = label;

    /// <summary>What the level button shows: the full label, or its position (1…n) in a long numbered list.</summary>
    public string ShortLabel { get; } = shortLabel ?? label;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>A device-side EQ preset.</summary>
public sealed partial class EqualizerPresetViewModel(string id, string label) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>A boolean device setting.</summary>
public sealed partial class DeviceToggleViewModel(DeviceToggle toggle, string label, string description) : ObservableObject
{
    public DeviceToggle Toggle { get; } = toggle;
    public string Label { get; } = label;
    public string Description { get; } = description;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    public partial bool IsKnown { get; set; }

    [ObservableProperty]
    public partial bool IsPending { get; set; }
}

/// <summary>
/// The single UI-facing projection of <see cref="IDeviceStateStore"/>. The main window, the tray
/// panel and the connection popup all bind to this one instance, so they can never disagree.
/// </summary>
public sealed partial class DeviceViewModel : ObservableObject
{
    private readonly IDeviceStateStore _store;
    private readonly IDeviceCommandService _commands;
    private readonly ISettingsStore _settings;
    private readonly IDeviceResourceProvider _resources;
    private readonly DispatcherQueue _dispatcher;
    private int _applyQueued;
    private string? _profileKey;

    public DeviceViewModel(IDeviceStateStore store, IDeviceCommandService commands, ISettingsStore settings, IDeviceResourceProvider resources, DispatcherQueue dispatcher)
    {
        _store = store;
        _commands = commands;
        _settings = settings;
        _resources = resources;
        _dispatcher = dispatcher;
        _store.StateChanged += (_, _) => QueueApply();
        _resources.Changed += (_, _) => QueueApply();
        _appliedSettings = SettingsInputs.Of(_settings.Current);
        _settings.Changed += OnSettingsChanged;
        Apply(_store.Current);
    }

    /// <summary>The settings this projection reads; any other settings change leaves it alone.</summary>
    private readonly record struct SettingsInputs(bool Experimental, bool? ShowAudioTransportSwitch, int LowBatteryThreshold)
    {
        public static SettingsInputs Of(AppSettings s) => new(s.EnableExperimentalFeatures, s.ShowAudioTransportSwitch, s.LowBatteryThreshold);
    }

    private readonly Lock _settingsGate = new();
    private SettingsInputs _appliedSettings;

    /// <summary>
    /// Rebuilding the option lists recreates the noise, EQ and switch view models every page is bound to, so it only
    /// happens when the experimental switch (which decides the MOONDROP switches offered) changed; the transport switch
    /// and the low-battery level only need the state projected again.
    /// </summary>
    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        var next = SettingsInputs.Of(settings);
        SettingsInputs previous;
        lock (_settingsGate)
        {
            previous = _appliedSettings;
            _appliedSettings = next;
        }
        if (next == previous) return;
        QueueApply(rebuildOptions: next.Experimental != previous.Experimental);
    }

    public BatteryItemViewModel Left { get; } = new(BatteryComponent.Left);
    public BatteryItemViewModel Right { get; } = new(BatteryComponent.Right);
    public BatteryItemViewModel Case { get; } = new(BatteryComponent.Case);

    public ObservableCollection<NoiseLevelViewModel> NoiseLevels { get; } = [];
    public ObservableCollection<NoiseLevelViewModel> AdaptiveLevels { get; } = [];
    public ObservableCollection<NoiseLevelViewModel> TransparencyLevels { get; } = [];
    /// <summary>
    /// The earbuds' own sub-modes of the selected noise mode, kept as a device option (EarFun's ANC and transparency
    /// sub-modes); the tray panel shows them under the mode buttons, the Controls page as that option's list.
    /// </summary>
    public ObservableCollection<NoiseLevelViewModel> NoiseSubModes { get; } = [];
    /// <summary>EarFun's manual noise-cancelling levels, shown below the sub-modes while "Manual" is selected.</summary>
    public ObservableCollection<NoiseLevelViewModel> NoiseManualLevels { get; } = [];
    public ObservableCollection<EqualizerPresetViewModel> EqualizerPresets { get; } = [];
    public ObservableCollection<DeviceToggleViewModel> Toggles { get; } = [];

    [ObservableProperty] public partial bool HasDevice { get; set; }
    [ObservableProperty] public partial string DeviceName { get; set; } = string.Empty;
    [ObservableProperty] public partial string ModelName { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsGenericModel { get; set; }
    /// <summary>Changes when the offered settings change (model, or what these earbuds report).</summary>
    [ObservableProperty] public partial string ProfileKey { get; set; } = string.Empty;
    /// <summary>Banner text for earbuds the official client does not list either.</summary>
    [ObservableProperty] public partial string GenericModelMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial DeviceConnectionState Connection { get; set; }
    [ObservableProperty] public partial string ConnectionText { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsReady { get; set; }
    [ObservableProperty] public partial bool IsBusyConnecting { get; set; }
    [ObservableProperty] public partial bool IsControlStandby { get; set; }
    [ObservableProperty] public partial bool IsControlUnavailable { get; set; }
    [ObservableProperty] public partial bool IsLinkDown { get; set; }
    /// <summary>Bluetooth earbuds linked to this PC: "Disconnect" is offered.</summary>
    [ObservableProperty] public partial bool CanDisconnect { get; set; }
    /// <summary>Bluetooth earbuds not linked, or disconnected in EncoDeck: "Connect" is offered.</summary>
    [ObservableProperty] public partial bool CanConnect { get; set; }
    [ObservableProperty] public partial bool IsChangingConnection { get; set; }
    /// <summary>Batteries fade while the earbuds are not linked: the levels are only the last ones read.</summary>
    [ObservableProperty] public partial double BatteryOpacity { get; set; } = 1;

    /// <summary>The audio runs over LE Audio (shown as an "LC3" tag next to the status).</summary>
    [ObservableProperty] public partial bool IsLeAudio { get; set; }
    /// <summary>Linked, and Windows plays these earbuds over Classic audio (not LE Audio).</summary>
    [ObservableProperty] public partial bool IsClassicAudio { get; set; }
    /// <summary>
    /// Earbuds set up for LE Audio on this PC (both LE bonds and the derived Classic bond): the earbuds panel offers
    /// "LC3 / Classic", which moves Windows between them without touching any pairing.
    /// </summary>
    [ObservableProperty] public partial bool CanSwitchAudioTransport { get; set; }
    [ObservableProperty] public partial bool IsSwitchingAudioTransport { get; set; }
    /// <summary>
    /// BlueCaster streams to these earbuds but neither it nor Windows carries their control channel. The
    /// BlueCaster tag already names the bridge in every other case, so only this one takes room above the page.
    /// </summary>
    [ObservableProperty] public partial bool HasBridgeNotice { get; set; }
    /// <summary>Connected only through the bridge: Windows does not see the earbuds, so their controls are unavailable.</summary>
    [ObservableProperty] public partial bool IsBridgeOnly { get; set; }
    [ObservableProperty] public partial string BridgeMessage { get; set; } = string.Empty;
    /// <summary>BlueCaster streams to these earbuds: an BlueCaster tag next to the status.</summary>
    [ObservableProperty] public partial bool HasBridgeBadge { get; set; }
    [ObservableProperty] public partial string BridgeBadgeDescription { get; set; } = string.Empty;
    /// <summary>Audio codec or link evidence, with its source visible in the label.</summary>
    [ObservableProperty] public partial string CodecLabel { get; set; } = string.Empty;
    [ObservableProperty] public partial string CodecDescription { get; set; } = string.Empty;
    [ObservableProperty] public partial bool HasCodec { get; set; }
    /// <summary>The tag names a codec rather than only the link (A2DP whose codec Windows has not logged).</summary>
    [ObservableProperty] public partial bool CodecIsDetailed { get; set; } = true;
    /// <summary>The tag is plain A2DP because Windows' codec log is off: clicking it offers to turn it on.</summary>
    [ObservableProperty] public partial bool CodecCanEnable { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDeviceMotion))] public partial string? DeviceImagePath { get; set; }
    [ObservableProperty] public partial string? LeftArtworkPath { get; set; }
    [ObservableProperty] public partial string? RightArtworkPath { get; set; }
    [ObservableProperty] public partial string? CaseArtworkPath { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDeviceMotion))] public partial bool HasComponentArtwork { get; set; }
    /// <summary>HeyMelody's 360° device model (turntable WebP) for the home page, when available.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDeviceMotion)), NotifyPropertyChangedFor(nameof(IsGenericMotion))] public partial string? DeviceModelPath { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDeviceMotion)), NotifyPropertyChangedFor(nameof(IsGenericMotion))] public partial string? DeviceMotionPath { get; set; }
    [ObservableProperty] public partial bool DeviceMotionIsVideo { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDeviceMotion))] public partial string? DeviceMotionDarkPath { get; set; }
    public bool HasDeviceMotion => DeviceModelPath is null && (!HasComponentArtwork || DeviceImagePath is not null || DeviceMotionPath is not null || DeviceMotionDarkPath is not null);
    public bool IsGenericMotion => DeviceModelPath is null && DeviceMotionPath is null;
    [ObservableProperty] public partial bool HasDeviceImage { get; set; }

    /// <summary>Selects the headphones illustration when no product image is available.</summary>
    [ObservableProperty] public partial bool IsHeadphones { get; set; }
    [ObservableProperty] public partial string? PopupMediaPath { get; set; }
    [ObservableProperty] public partial bool PopupMediaIsVideo { get; set; }
    /// <summary>Night variant of the pop-up media (HeyMelody ships one per theme); falls back to the day one.</summary>
    [ObservableProperty] public partial string? PopupMediaDarkPath { get; set; }
    [ObservableProperty] public partial bool PopupMediaDarkIsVideo { get; set; }

    /// <summary>Key used to look up this device's images and animations.</summary>
    [ObservableProperty] public partial DeviceResourceKey? ResourceKey { get; private set; }

    [ObservableProperty] public partial bool IsNoiseAvailable { get; set; }
    [ObservableProperty] public partial bool IsNoisePending { get; set; }
    [ObservableProperty] public partial bool IsOffSelected { get; set; }
    [ObservableProperty] public partial bool IsAncSelected { get; set; }
    [ObservableProperty] public partial bool IsTransparencySelected { get; set; }
    [ObservableProperty] public partial bool IsAdaptiveSelected { get; set; }
    [ObservableProperty] public partial bool HasAdaptiveMode { get; set; }
    [ObservableProperty] public partial bool ShowAdaptiveLevels { get; set; }
    [ObservableProperty] public partial bool HasOffMode { get; set; }
    [ObservableProperty] public partial bool HasAncMode { get; set; }
    [ObservableProperty] public partial bool HasTransparencyMode { get; set; }
    [ObservableProperty] public partial bool ShowNoiseLevels { get; set; }
    [ObservableProperty] public partial bool ShowTransparencyLevels { get; set; }
    [ObservableProperty] public partial bool ShowNoiseSubModes { get; set; }
    [ObservableProperty] public partial string NoiseSubModesTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsNoiseSubModePending { get; set; }
    [ObservableProperty] public partial bool ShowNoiseManualLevels { get; set; }
    [ObservableProperty] public partial string NoiseText { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsEqualizerAvailable { get; set; }
    [ObservableProperty] public partial string EqualizerText { get; set; } = string.Empty;

    /// <summary>Band values (dB offsets, -6..+6) the device reported for the active preset.</summary>
    [ObservableProperty] public partial IReadOnlyList<int> EqualizerBands { get; set; } = [];

    /// <summary>True when the active preset's band values can be overwritten (Sony manual / custom slots).</summary>
    [ObservableProperty] public partial bool CanEditEqualizerBands { get; set; }

    [ObservableProperty] public partial string FirmwareText { get; set; } = string.Empty;

    /// <summary>Devices page: the firmware the earbuds reported (per part where they report several).</summary>
    [ObservableProperty] public partial string FirmwareVersionText { get; set; } = string.Empty;

    /// <summary>Devices page: the product id the earbuds reported, or their model code.</summary>
    [ObservableProperty] public partial string ProductIdText { get; set; } = string.Empty;

    /// <summary>Devices page: the connected earbuds take a factory reset command.</summary>
    [ObservableProperty] public partial bool CanFactoryReset { get; set; }
    [ObservableProperty] public partial string LastUpdatedText { get; set; } = string.Empty;
    [ObservableProperty] public partial string TrayToolTip { get; set; } = "EncoDeck";

    [ObservableProperty] public partial bool HasError { get; set; }
    [ObservableProperty] public partial string ErrorMessage { get; set; } = string.Empty;

    public IDeviceProfile? Profile { get; private set; }

    public DeviceState Current => _store.Current;

    [RelayCommand]
    private async Task SetNoiseModeAsync(string mode)
    {
        if (!Enum.TryParse<NoiseControlMode>(mode, out var target)) return;
        await RunAsync(() => _commands.SetNoiseControlAsync(new NoiseControlState(target)));
    }

    [RelayCommand]
    private async Task SetNoiseLevelAsync(string levelId)
    {
        var option = Profile?.NoiseControlOptions.FirstOrDefault(o => o.LevelId == levelId);
        if (option is null) return;
        await RunAsync(() => _commands.SetNoiseControlAsync(option.ToState()));
    }

    [RelayCommand]
    private async Task SetNoiseSubModeAsync(string value)
    {
        if (_noiseSubModeOption is not { } id || !int.TryParse(value, out int target) || IsNoiseSubModePending) return;
        if (target == EarFunSettings.ManualSubMode)
        {
            // "Manual" itself is not a wire value: resume the last manual level seen, else the strongest.
            if (_manualLevel is not { } level) return;
            target = level;
        }
        IsNoiseSubModePending = true;
        try { await RunAsync(() => App.Instance.Host.Devices.SetOptionAsync(id, target)); }
        finally { IsNoiseSubModePending = false; }
    }

    private readonly Dictionary<NoiseControlMode, string> _lastNoiseLevels = [];

    /// <summary>
    /// The mode a noise control shows as chosen while the earbuds have not answered yet: the level and
    /// sub-mode rows follow it at once. Null when nothing waits.
    /// </summary>
    public NoiseControlMode? NoiseModePreview
    {
        get => _noiseModePreview;
        set
        {
            if (_noiseModePreview == value) return;
            _noiseModePreview = value;
            ApplyNoise(_store.Current, Profile);
            OnPropertyChanged();
        }
    }
    private NoiseControlMode? _noiseModePreview;

    private string? _noiseSubModeOption;
    private string? _noiseSubModeSignature;
    private int? _manualLevel;

    [RelayCommand]
    private async Task SetEqualizerAsync(string presetId)
    {
        await RunAsync(() => _commands.SetEqualizerPresetAsync(presetId));
    }

    /// <summary>Pushes edited band values (dB offsets) for the active manual/custom preset.</summary>
    public async Task SetEqualizerBandsAsync(IReadOnlyList<int> bands)
    {
        await RunAsync(() => _commands.SetEqualizerBandsAsync(bands));
    }

    public async Task SetToggleAsync(DeviceToggle toggle, bool enabled)
    {
        await RunAsync(() => _commands.SetToggleAsync(toggle, enabled));
    }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(() => _commands.RefreshAsync());

    [RelayCommand]
    private Task ReconnectAsync() => RunAsync(() => _commands.ReconnectAsync());

    /// <summary>Disconnects the earbuds from this PC; EncoDeck then leaves them alone until "Connect".</summary>
    [RelayCommand]
    private Task DisconnectDeviceAsync() => ChangeConnectionAsync((devices, id) => devices.DisconnectDeviceAsync(id));

    /// <summary>
    /// With dual connection off: has the earbuds connect another device and disconnects this PC as "Disconnect" does
    /// (IDeviceManager.HandOverAsync), so neither the control channel nor the LE links bring them back.
    /// </summary>
    public Task HandOverAsync(byte[] otherDevice) => ChangeConnectionAsync((devices, id) => devices.HandOverAsync(id, otherDevice));

    [RelayCommand]
    private Task ConnectDeviceAsync() => ChangeConnectionAsync((devices, id) => devices.ConnectDeviceAsync(id));

    private async Task ChangeConnectionAsync(Func<EncoDeck.Bluetooth.IDeviceManager, string, Task<CommandResult>> change)
    {
        if (IsChangingConnection || _store.Current.Device is not { Transport: DeviceTransport.Bluetooth } device) return;
        IsChangingConnection = true;
        IsBusyConnecting = true;
        try
        {
            var devices = App.Instance.Host.Devices;
            await RunAsync(() => change(devices, device.DeviceId));
        }
        finally
        {
            IsChangingConnection = false;
            Apply(_store.Current, forceNotify: true);
        }
    }

    [RelayCommand]
    private void DismissError()
    {
        HasError = false;
        ErrorMessage = string.Empty;
    }

    /// <summary>Runs a device command, shows a failure in the error banner and re-projects the state.</summary>
    public async Task<CommandResult> RunCommandAsync(Func<Task<CommandResult>> action)
    {
        CommandResult result;
        try
        {
            result = await action();
        }
        catch (Exception ex)
        {
            result = new CommandResult(CommandStatus.TransportError, ex.Message);
        }
        if (!result.IsSuccess && result.Status != CommandStatus.Cancelled)
        {
            ErrorMessage = DescribeFailure(result);
            HasError = true;
        }
        // Re-project even on success: controls that were toggled locally must snap back to device truth.
        Apply(_store.Current, forceNotify: true);
        return result;
    }

    private Task RunAsync(Func<Task<CommandResult>> action) => RunCommandAsync(action);

    /// <summary>
    /// "LC3" or "Classic" in the earbuds panel: has Windows use LE Audio or Classic audio for these earbuds. The first
    /// time it asks (administrator prompt) for the one permission it needs, restarting Windows' Bluetooth audio service.
    /// </summary>
    [RelayCommand]
    private async Task SwitchAudioTransportAsync(string target)
    {
        bool toLeAudio = target == "le";
        if (IsSwitchingAudioTransport || toLeAudio == IsLeAudio || _store.Current.Device is not { Transport: DeviceTransport.Bluetooth } device) return;
        IsSwitchingAudioTransport = true;
        try
        {
            if (!EncoDeck.Bluetooth.LeAudio.WindowsAudioTransport.CanRestartService)
                await EncoDeck.Bluetooth.LeAudio.WindowsAudioTransport.AuthorizeAsync();
            ulong address = device.Address.Value;
            var result = await EncoDeck.Bluetooth.LeAudio.LeAudioPairing.SwitchTransportAsync(address, toLeAudio, null, CancellationToken.None,
                token => App.Instance.Host.Devices.ReconnectClassicLinkAsync(address, token), makeDefault: true);
            if (result.Outcome is not (EncoDeck.Bluetooth.LeAudio.LeAudioPairingOutcome.Paired or EncoDeck.Bluetooth.LeAudio.LeAudioPairingOutcome.SwitchedToClassic))
            {
                ErrorMessage = Loc.Get($"LeAudio_Result_{result.Outcome}");
                HasError = true;
            }
        }
        catch (OperationCanceledException)
        {
            // The administrator prompt was declined: nothing changed.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErrorMessage = Loc.Format("LeAudio_Error", ex.Message);
            HasError = true;
        }
        finally
        {
            IsSwitchingAudioTransport = false;
            Apply(_store.Current, forceNotify: true);
        }
    }

    private string DescribeFailure(CommandResult result) => (result.Status, result.Detail) switch
    {
        // Reasons the official client reports with its own message.
        (CommandStatus.Rejected, OppoDeviceController.WearRequiredDetail) => Loc.Get("Error_WearRequired"),
        (CommandStatus.Rejected, OppoDeviceController.LeAudioNoiseRejectedDetail) => Loc.Get("Error_LeAudioNoiseRejected"),
        (CommandStatus.Rejected, "busy-other-device") => Loc.Get("Error_BusyOtherDevice"),
        (CommandStatus.Rejected, EncoDeck.Protocol.Brands.Xiaomi.XiaomiProtocol.FindWornDetail) => Loc.Get("Error_FindWhileWorn"),
        (CommandStatus.Rejected, "battery-low") => Loc.Get("Error_BatteryLow"),
        (CommandStatus.Rejected, "at-least-two") => Loc.Get("Error_CycleAtLeastTwo"),
        (CommandStatus.Rejected, "at-least-one") => Loc.Get("Error_CycleAtLeastOne"),
        (CommandStatus.Rejected, "remove-connected") => Loc.Get("Error_RemoveConnected"),
        (CommandStatus.Rejected, "le-audio-multipoint") => Loc.Get("Error_LeAudioMultipoint"),
        (CommandStatus.Rejected, "max-presets") => Loc.Get("Error_MaxPresets"),
        (CommandStatus.Rejected, "invalid-name") => Loc.Get("Error_InvalidName"),
        (CommandStatus.Rejected, EncoDeck.Protocol.Brands.Edifier.EdifierDeviceController.SceneUnavailableDetail) => Loc.Get("Error_SceneUnavailable"),
        (CommandStatus.Timeout, _) => Loc.Get("Error_Timeout"),
        (CommandStatus.TransportError, _) => Loc.Get("Error_Transport"),
        (CommandStatus.Rejected, _) => Loc.Get("Error_Rejected"),
        (CommandStatus.Unsupported, _) => Loc.Get("Error_Unsupported"),
        (CommandStatus.NotConnected, _) when _store.Current.LinkRestarting => Loc.Get("Error_Reconnecting"),
        (CommandStatus.NotConnected, _) => Loc.Get("Error_NotConnected"),
        _ => result.ToString(),
    };

    private void QueueApply(bool rebuildOptions = false)
    {
        if (rebuildOptions) _profileKey = null;
        if (Interlocked.Exchange(ref _applyQueued, 1) == 1) return;
        _dispatcher.TryEnqueue(DispatcherQueuePriority.Normal, () =>
        {
            Volatile.Write(ref _applyQueued, 0);
            Apply(_store.Current);
        });
    }

    /// <summary>Manual demos (BrandDemo) set their own artwork; state changes then leave it alone, so the
    /// paths never briefly flip (which would restart the stage animation).</summary>
    internal bool ArtworkPinned { get; set; }

    private bool _homeDark;

    internal void SetHomeTheme(bool dark)
    {
        if (_homeDark == dark) return;
        _homeDark = dark;
        if (Artwork(DeviceResourceRole.DeviceAnimationDark) is { Origin: DeviceResourceOrigin.Custom, FromDefaultVariant: false })
            RefreshArtwork();
    }

    internal DeviceResourceFile? Artwork(DeviceResourceRole role)
    {
        if (ResourceKey is not { } key) return null;
        return ArtworkSelection.ForDevice(_resources, key, role);
    }

    internal void RefreshArtwork()
    {
        if (ArtworkPinned) return;
        var image = Artwork(DeviceResourceRole.Device);
        var left = Artwork(DeviceResourceRole.LeftBud);
        var right = Artwork(DeviceResourceRole.RightBud);
        var box = Artwork(DeviceResourceRole.Case);
        DeviceImagePath = image?.Path ?? DeviceImages.Resolve(Profile?.ImageKey);
        HasDeviceImage = DeviceImagePath is not null;
        LeftArtworkPath = left?.Path;
        RightArtworkPath = right?.Path;
        CaseArtworkPath = box?.Path;

        // An explicit Home choice wins over a downloaded turntable. A night-only choice
        // must still leave the original model and animation available in the light theme.
        var motion = Artwork(DeviceResourceRole.DeviceAnimation);
        var motionDark = Artwork(DeviceResourceRole.DeviceAnimationDark);
        if (image?.Origin == DeviceResourceOrigin.Custom)
        {
            if (motion?.Origin != DeviceResourceOrigin.Custom) motion = null;
            if (motionDark?.Origin != DeviceResourceOrigin.Custom) motionDark = null;
        }
        var currentMotion = _homeDark ? motionDark ?? motion : motion;
        DeviceModelPath = image?.Origin == DeviceResourceOrigin.Custom || currentMotion?.Origin == DeviceResourceOrigin.Custom
            ? null : Artwork(DeviceResourceRole.DeviceModel)?.Path;
        DeviceMotionIsVideo = motion?.Kind == DeviceResourceKind.Video;
        DeviceMotionPath = motion?.Path;
        DeviceMotionDarkPath = motionDark?.Path;
        HasComponentArtwork = left?.Origin == DeviceResourceOrigin.Custom || right?.Origin == DeviceResourceOrigin.Custom || box?.Origin == DeviceResourceOrigin.Custom
            || (DeviceImagePath is null && DeviceModelPath is null && currentMotion is null && (left is not null || right is not null || box is not null));

        var popup = Artwork(DeviceResourceRole.PopupAnimation);
        var popupDark = Artwork(DeviceResourceRole.PopupAnimationDark) ?? popup;
        PopupMediaPath = popup?.Path ?? DeviceImagePath;
        PopupMediaIsVideo = popup?.Kind == DeviceResourceKind.Video;
        PopupMediaDarkPath = popupDark?.Path ?? DeviceImagePath;
        PopupMediaDarkIsVideo = popupDark?.Kind == DeviceResourceKind.Video;
    }

    private void Apply(DeviceState state, bool forceNotify = false)
    {
        var now = DateTimeOffset.UtcNow;
        var profile = state.Profile;
        Profile = profile;
        HasDevice = state.Device is not null;
        if (!ArtworkPinned) DeviceName = state.Device?.Name ?? Loc.Get("Device_None");
        ModelName = profile?.DisplayName ?? string.Empty;
        IsGenericModel = profile?.ModelId == "oppo-generic" && state.ProductId is not null;
        GenericModelMessage = state.ProductId is { } unknownPid ? Loc.Format("Home_GenericModel_Message", unknownPid.ToString("X6")) : string.Empty;
        ProfileKey = profile switch
        {
            OppoDeviceProfile oppo => oppo.Definition.ProfileKey,
            EncoDeck.Protocol.Brands.Moondrop.MoondropProfile moondrop => moondrop.ProfileKey,
            // Other brands keep their model id while live answers add features (Xiaomi configs,
            // Sony EQ, HUAWEI spatial), so the key must change with what the profile offers.
            { } other => $"{other.ModelId}|{OfferSignature(other)}",
            null => string.Empty,
        };
        Connection = state.Connection;
        ConnectionText = DescribeConnection(state.Connection);
        IsReady = state.Connection == DeviceConnectionState.ControlReady;
        IsBusyConnecting = IsChangingConnection || state.Connection is DeviceConnectionState.ControlConnecting or DeviceConnectionState.Reconnecting or DeviceConnectionState.AudioConnected;
        IsControlStandby = state.Connection == DeviceConnectionState.ControlStandby;
        IsControlUnavailable = state.Connection == DeviceConnectionState.ControlUnavailable;
        // A dropped link leaves its "no response" error behind; it is stale once the session is back.
        if (HasError && state.Connection == DeviceConnectionState.ControlReady
            && ErrorMessage == Loc.Get(state.LinkRestarting ? "Error_Reconnecting" : "Error_NotConnected"))
            DismissError();
        IsLinkDown = state.Connection is DeviceConnectionState.PairedNotConnected or DeviceConnectionState.Disconnected or DeviceConnectionState.DisconnectedByUser;
        IsLeAudio = state.IsLeAudio && !IsLinkDown;
        // BlueCaster streams to these earbuds over its own adapter: Windows (and so the control
        // channel) may not see them at all, but they are connected, and the codec is the bridge's.
        IsBridgeOnly = state.Bridge is not null && !state.Connection.IsLinkUp();
        HasBridgeNotice = IsBridgeOnly && state.Bridge is { IsStreaming: true };
        BridgeMessage = HasBridgeNotice ? Loc.Format("Home_Bridge_Only", DescribeBridge(state.Bridge!)) : string.Empty;
        HasBridgeBadge = state.Device?.Transport == DeviceTransport.Bluetooth && state.Bridge is { IsStreaming: true };
        // With A2DPWB 2.0.2 the control channel itself can run through the bridge.
        BridgeBadgeDescription = HasBridgeBadge
            ? Loc.Format(IsBridgeOnly ? "Badge_Bridge_AudioOnly" : state.LinkViaBridge ? "Badge_Bridge_Control" : "Badge_Bridge_Windows", DescribeBridge(state.Bridge!))
            : string.Empty;
        if (state.Bridge is { } bridge && IsBridgeOnly)
        {
            ConnectionText = Loc.Get(bridge.IsStreaming ? "Connection_Bridge" : "Connection_BridgeConnecting");
            IsLinkDown = false;
            IsBusyConnecting = !bridge.IsStreaming;
            IsLeAudio = false;
        }
        IsClassicAudio = !IsLeAudio && !IsLinkDown && !IsBridgeOnly && state.Connection.IsLinkUp();
        // Earbuds BlueCaster carries are disconnected by stopping its stream, and connected by starting it (DeviceManager).
        bool bluetooth = state.Device is { Transport: DeviceTransport.Bluetooth };
        CanDisconnect = bluetooth && (state.Connection.IsLinkUp() || state.Bridge is not null);
        CanConnect = bluetooth && IsLinkDown;
        BatteryOpacity = IsLinkDown ? 0.35 : 1;
        CanSwitchAudioTransport = _settings.Current.ShowAudioTransportSwitch != false
            && profile is OppoDeviceProfile { Definition.SupportsLeAudioPairing: true }
            && state.LeAudioLinks is { PrimaryBonded: true, SecondaryBonded: true }
            && state.Device is { Transport: DeviceTransport.Bluetooth } switchable
            // Earbuds kept on LE alone (no Classic bond) cannot use Classic audio.
            && EncoDeck.Bluetooth.LeAudio.LeAudioOnlyDevices.Find(switchable.DeviceId) is null
            && !IsLinkDown && !IsBridgeOnly;
        var codecDisplay = CodecDisplay.Resolve(state);
        CodecLabel = codecDisplay.Kind switch
        {
            // The BlueCaster tag beside a bridge stream already names its source.
            CodecDisplayKind.BridgeStream or CodecDisplayKind.WindowsStream or CodecDisplayKind.LhdcStream => codecDisplay.Codec!,
            // Windows' LE Audio output is active, and LE Audio on Windows is always LC3.
            CodecDisplayKind.LeLink => "LC3",
            // Only the Classic link is known: the earbuds' own codec report is never shown.
            CodecDisplayKind.A2dpLogOff or CodecDisplayKind.A2dpNotLogged or CodecDisplayKind.A2dpOtherDriver => "A2DP",
            // An unknown bridge codec shows no tag at all (the diagnostics still record why).
            _ => string.Empty,
        };
        CodecDescription = codecDisplay.Kind switch
        {
            CodecDisplayKind.BridgeStream => Loc.Format("Codec_BridgeDescription", codecDisplay.Codec),
            CodecDisplayKind.WindowsStream => Loc.Format("Codec_WindowsDescription", codecDisplay.Codec),
            CodecDisplayKind.LhdcStream => state.LhdcKbps > 0 ? Loc.Format("Codec_LhdcStreamingDescription", state.LhdcKbps)
                : Loc.Get("Codec_LhdcDescription"),
            CodecDisplayKind.LeLink => Loc.Get("Codec_LeAudioDescription"),
            CodecDisplayKind.A2dpLogOff => Loc.Get("Codec_A2dpDescription"),
            CodecDisplayKind.A2dpNotLogged => Loc.Get("Codec_A2dpNotLoggedDescription"),
            CodecDisplayKind.A2dpOtherDriver => Loc.Get("Codec_OtherDriverDescription"),
            _ => string.Empty,
        };
        CodecIsDetailed = codecDisplay.Kind is not (CodecDisplayKind.A2dpLogOff or CodecDisplayKind.A2dpNotLogged or CodecDisplayKind.A2dpOtherDriver);
        CodecCanEnable = codecDisplay.Kind == CodecDisplayKind.A2dpLogOff;
        HasCodec = CodecLabel.Length > 0;
        // One earbud worn while the other charges is ordinary use; warn only when the other should be up.
        if (LeAudioStatus.IsMissingEarbud(state, warnWithoutWear: profile is OppoDeviceProfile))
            ConnectionText = Loc.Get("Connection_LeAudioSingleEar");
        // Switched to LE Audio but LC3 is not up (e.g. after the case reopened): the earbuds only come
        // back over LE once they advertise; EncoDeck keeps the existing bond ready to reconnect. OPPO
        // control over GATT waits for that link; earbuds controlled over Classic (also those EncoDeck switches
        // between LC3 and Classic, which keep their derived Classic bond) show their own state meanwhile.
        if (LeAudioStatus.IsWaitingForLeAudio(state, controlNeedsLeAudio: profile is OppoDeviceProfile { Definition.SupportsLeAudioPairing: false }) && !IsBridgeOnly)
            ConnectionText = Loc.Get("Connection_WaitingForLeAudio");
        // Until the earbuds connect and report their ids, use the ones remembered from last time
        // (restored by the device cache) or the model's own product id, so the art shows at once.
        uint? productId = state.ProductId;
        if (productId is null && profile is OppoDeviceProfile { Definition.ProductIds: [var modelProductId, ..] }) productId = modelProductId;
        ResourceKey = DeviceResourceKey.FromState(state, productId);
        IsHeadphones = profile?.Form == DeviceForm.Headphones;
        RefreshArtwork();

        foreach (var item in new[] { Left, Right, Case }) item.SetSingleBattery(IsHeadphones);
        bool batteryReady = IsReady || (state.Connection is DeviceConnectionState.UsbReceiverConnected or DeviceConnectionState.UsbHeadsetConnected && state.LastResponseAt is not null);
        int lowThreshold = _settings.Current.LowBatteryThreshold;
        Left.Apply(state.Battery.Left, batteryReady, now, lowThreshold);
        Right.Apply(state.Battery.Right, batteryReady, now, lowThreshold);
        Case.Apply(state.Battery.Case, batteryReady, now, lowThreshold);

        RebuildOptionsIfNeeded(profile);
        ApplyNoise(state, profile);
        // A Barracuda X on its USB receiver has no control channel; its read-back settings make it controllable.
        bool controlReady = IsReady || FeaturesViewModel.IsUsbSettingsReady(state);
        ApplyEqualizer(state, profile, controlReady);
        ApplyToggles(state, controlReady);

        FirmwareText = state.Firmware?.Value is { } fw ? DescribeFirmware(fw, profile) : string.Empty;
        FirmwareVersionText = state.Firmware?.Value is { } version ? DescribeFirmwareVersion(version) : string.Empty;
        ProductIdText = state.ProductId is { } pid ? pid.ToString("X6")
            : state.Firmware?.Value.ModelCode is { Length: > 0 } code && code != profile?.DisplayName ? code : string.Empty;
        CanFactoryReset = IsReady && profile?.Capabilities.Get(DeviceCapability.FactoryReset).Support == CapabilitySupport.Supported;
        var newest = new[] { state.Battery.Left?.Timestamp, state.Battery.Right?.Timestamp, state.NoiseControl?.Timestamp, state.LastResponseAt }.Max();
        LastUpdatedText = newest is { } t && IsReady ? Loc.Format("Status_UpdatedAt", t.ToLocalTime().ToString("T")) : string.Empty;

        if (state.LastError is { } error && state.Connection is DeviceConnectionState.ControlUnavailable && !HasError)
        {
            ErrorMessage = error.ResourceKey is { } key ? Loc.Get(key) : error.Message;
        }

        TrayToolTip = BuildToolTip();
        if (forceNotify)
        {
            OnPropertyChanged(nameof(IsOffSelected));
            OnPropertyChanged(nameof(IsAncSelected));
            OnPropertyChanged(nameof(IsTransparencySelected));
            OnPropertyChanged(nameof(IsAdaptiveSelected));
        }
    }

    private static string OfferSignature(IDeviceProfile profile) => string.Join(';',
        string.Concat(Enum.GetValues<DeviceCapability>().Select(c => (char)('0' + (int)profile.Capabilities.Get(c).Support))),
        string.Join(',', profile.NoiseControlOptions.Select(o => $"{o.Mode}/{o.LevelId}/{o.Support}")),
        string.Join(',', profile.EqualizerPresets.Select(p => $"{p.Id}/{p.Support}")),
        profile switch
        {
            IControllableProfile controllable => string.Join(',', controllable.Toggles.Order()),
            UsbHeadsetProfile usb => $"{string.Join(',', usb.Toggles)}/{string.Join(',', usb.AutoPowerOffMinutes)}",
            _ => string.Empty,
        });

    private void RebuildOptionsIfNeeded(IDeviceProfile? profile)
    {
        string key = ProfileKey;
        if (key == _profileKey) return;
        _profileKey = key;

        NoiseLevels.Clear();
        AdaptiveLevels.Clear();
        TransparencyLevels.Clear();
        EqualizerPresets.Clear();
        Toggles.Clear();
        if (profile is null) return;

        AddLevels(NoiseLevels, NoiseControlMode.NoiseCancellation);
        AddLevels(AdaptiveLevels, NoiseControlMode.Adaptive);
        AddLevels(TransparencyLevels, NoiseControlMode.Transparency);

        // A long list (REDMI Buds 8 Pro: 20 ANC steps) shows each level by its number.
        void AddLevels(ObservableCollection<NoiseLevelViewModel> target, NoiseControlMode mode)
        {
            var options = profile.NoiseControlOptions.Where(o => o.Mode == mode && o.LevelId is not null && IsNoiseAllowed(o.Support)).ToList();
            bool numbered = options.Count > NoiseLevelViewModel.ManyLevels;
            for (int i = 0; i < options.Count; i++)
                target.Add(new NoiseLevelViewModel(options[i].LevelId!, Text(options[i].ResourceKey, options[i].DisplayName), numbered ? (i + 1).ToString(CultureInfo.CurrentCulture) : null));
        }
        if (profile.Capabilities.IsAvailable(DeviceCapability.Equalizer, allowExperimental: false))
        {
            foreach (var preset in profile.EqualizerPresets.Where(p => IsAllowed(p.Support)))
            {
                EqualizerPresets.Add(new EqualizerPresetViewModel(preset.Id, Text(preset.ResourceKey, preset.DisplayName)));
            }
        }
        // "More settings" switches; game mode, dual connection, head gestures and the bass engine
        // have their own sections, as in the official client.
        AddToggle(profile, DeviceToggle.InEarDetection);
        if (profile is EncoDeck.Protocol.Brands.Moondrop.MoondropProfile) AddToggle(profile, DeviceToggle.ChannelSwap);
        AddToggle(profile, DeviceToggle.AutoVolume);
        AddToggle(profile, DeviceToggle.WindNoiseReduction);
        AddToggle(profile, DeviceToggle.AutoAnswerCalls);
        AddToggle(profile, DeviceToggle.SleepDetection);
        AddToggle(profile, DeviceToggle.SwiftPair);
        AddToggle(profile, DeviceToggle.VoiceCommands);
        AddToggle(profile, DeviceToggle.SpeakToChat);
        AddToggle(profile, DeviceToggle.Upscaling);
        AddToggle(profile, DeviceToggle.TouchControls);
        AddToggle(profile, DeviceToggle.DoNotDisturb);
        if (profile is EncoDeck.Protocol.Brands.Moondrop.MoondropProfile)
        {
            AddToggle(profile, DeviceToggle.HiRes);
            AddToggle(profile, DeviceToggle.Ldac);
            AddToggle(profile, DeviceToggle.Lc3);
            AddToggle(profile, DeviceToggle.IndicatorLight);
            AddToggle(profile, DeviceToggle.PromptTone);
        }
        if (profile is EncoDeck.Protocol.Brands.EarFun.EarFunProfile earfun)
        {
            AddToggle(profile, DeviceToggle.Ldac, earfun.Model.Has("dual") ? "Toggle_Ldac_EarFun_Description" : null);
            AddToggle(profile, DeviceToggle.AptXAdaptive);
            AddToggle(profile, DeviceToggle.AptXLossless);
        }
        if (profile is EncoDeck.Protocol.Brands.Wingcloud.WingcloudX5sProProfile wingcloud)
        {
            // Switching LDAC restarts the earbuds' radio, and it excludes the surround effect.
            if (wingcloud.Capabilities.IsAvailable(DeviceCapability.SpatialAudio, false))
            {
                AddToggle(profile, DeviceToggle.Ldac, "Toggle_Ldac_Wingcloud_Description");
                AddToggle(profile, DeviceToggle.SpatialAudio);
            }
        }

        bool IsNoiseAllowed(CapabilitySupport support) => IsAllowed(support)
            || (support == CapabilitySupport.Experimental && AllowExperimentalNoise(profile));
        bool Has(NoiseControlMode mode) => profile.NoiseControlOptions.Any(o => o.Mode == mode && IsNoiseAllowed(o.Support));
        HasOffMode = Has(NoiseControlMode.Off);
        HasAncMode = Has(NoiseControlMode.NoiseCancellation);
        HasTransparencyMode = Has(NoiseControlMode.Transparency);
        HasAdaptiveMode = Has(NoiseControlMode.Adaptive);
    }

    private void AddToggle(IDeviceProfile profile, DeviceToggle toggle, string? descriptionKey = null)
    {
        bool offered = profile is OppoDeviceProfile { Definition: var model }
            ? model.FeatureSwitches.Any(f => f.Toggle == toggle && f.Support == CapabilitySupport.Supported)
            : profile is IControllableProfile other ? other.Toggles.Contains(toggle)
                && (other is not EncoDeck.Protocol.Brands.Moondrop.MoondropProfile moondrop
                    || moondrop.Capabilities.IsAvailable(EncoDeck.Protocol.Brands.Moondrop.MoondropProfile.ToggleCapability(toggle), _settings.Current.EnableExperimentalFeatures))
            : profile is UsbHeadsetProfile usb && usb.Toggles.Contains(toggle);
        if (!offered) return;
        Toggles.Add(new DeviceToggleViewModel(toggle, Loc.Get($"Toggle_{toggle}"), Loc.Get(descriptionKey ?? $"Toggle_{toggle}_Description")));
    }

    private bool AllowExperimentalNoise(IDeviceProfile profile) =>
        profile is EncoDeck.Protocol.Brands.Edifier.EdifierProfile && _settings.Current.EnableExperimentalFeatures;

    private void ApplyNoise(DeviceState state, IDeviceProfile? profile)
    {
        IsNoiseAvailable = IsReady && profile is not null && profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellation, AllowExperimentalNoise(profile));
        IsNoisePending = state.IsPending("noise-control");
        var noise = state.NoiseControl?.Value;
        IsOffSelected = noise?.Mode == NoiseControlMode.Off;
        IsAncSelected = noise?.Mode == NoiseControlMode.NoiseCancellation;
        IsAdaptiveSelected = noise?.Mode == NoiseControlMode.Adaptive;
        IsTransparencySelected = noise?.Mode == NoiseControlMode.Transparency;
        if (noise is { LevelId: { } seen }) _lastNoiseLevels[noise.Mode] = seen;
        // While a mode click waits for the earbuds, the rows below already belong to that mode,
        // showing the level last seen in it; the confirmed state takes over once they answer.
        var shown = NoiseModePreview is { } preview && preview != noise?.Mode
            ? new NoiseControlState(preview, _lastNoiseLevels.GetValueOrDefault(preview))
            : noise;
        ShowNoiseLevels = shown?.Mode == NoiseControlMode.NoiseCancellation && NoiseLevels.Count > 0 && IsNoiseAvailable;
        ShowAdaptiveLevels = shown?.Mode == NoiseControlMode.Adaptive && AdaptiveLevels.Count > 1 && IsNoiseAvailable;
        ShowTransparencyLevels = shown?.Mode == NoiseControlMode.Transparency && TransparencyLevels.Count > 1 && IsNoiseAvailable;
        foreach (var level in NoiseLevels) level.IsSelected = ShowNoiseLevels && level.Id == shown?.LevelId;
        foreach (var level in AdaptiveLevels) level.IsSelected = ShowAdaptiveLevels && level.Id == shown?.LevelId;
        foreach (var level in TransparencyLevels) level.IsSelected = ShowTransparencyLevels && level.Id == shown?.LevelId;
        ApplyNoiseSubModes(state, profile, shown);

        if (noise is null)
        {
            NoiseText = IsReady ? Loc.Get("Noise_Unknown") : string.Empty;
        }
        else
        {
            var option = profile?.NoiseControlOptions.FirstOrDefault(o => o.Matches(noise));
            NoiseText = option is not null ? DescribeNoise(option) : Loc.Get($"NoiseMode_{noise.Mode}");
        }
    }

    /// <summary>
    /// The option holding the sub-mode of <paramref name="noise"/>: EarFun keeps one for plain noise cancelling (not
    /// for its separate wind reduction mode) and one for transparency, each read back from the earbuds.
    /// </summary>
    private static string? NoiseSubModeOption(IDeviceProfile? profile, NoiseControlState? noise) => profile is EncoDeck.Protocol.Brands.EarFun.EarFunProfile
        ? noise switch
        {
            { Mode: NoiseControlMode.NoiseCancellation, LevelId: null } => "earfun-sub",
            { Mode: NoiseControlMode.Transparency } => "earfun-ambient",
            _ => null,
        }
        : null;

    private void ApplyNoiseSubModes(DeviceState state, IDeviceProfile? profile, NoiseControlState? noise)
    {
        var option = NoiseSubModeOption(profile, noise) is { } id && state.Options.TryGetValue(id, out var observed) ? observed.Value : null;
        _noiseSubModeOption = option?.Id;
        string? signature = option is null ? null : $"{option.Id}|{string.Join(',', option.Choices.Select(c => $"{c.Value}:{c.LabelKey}:{c.Argument}"))}";
        IReadOnlyList<DeviceOptionChoice> choices = option?.Choices ?? [];
        var levels = EarFunSettings.ManualLevels(choices);
        if (signature != _noiseSubModeSignature)
        {
            _noiseSubModeSignature = signature;
            _manualLevel = levels.Count > 0 ? levels[^1].Value : null;
            Fill(NoiseSubModes, EarFunSettings.SubModeRow(choices));
            Fill(NoiseManualLevels, levels.Count > 1 ? levels : []);
        }
        bool manual = option is not null && levels.Any(l => l.Value == option.Value);
        if (manual) _manualLevel = option!.Value;
        NoiseSubModesTitle = option is null ? string.Empty : Loc.Get(option.LabelKey);
        ShowNoiseSubModes = IsNoiseAvailable && NoiseSubModes.Count > 1;
        ShowNoiseManualLevels = ShowNoiseSubModes && manual && NoiseManualLevels.Count > 1;
        string? selected = Id(manual ? EarFunSettings.ManualSubMode : option?.Value);
        foreach (var mode in NoiseSubModes) mode.IsSelected = mode.Id == selected;
        string? level = Id(option?.Value);
        foreach (var mode in NoiseManualLevels) mode.IsSelected = manual && mode.Id == level;

        static string? Id(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static void Fill(ObservableCollection<NoiseLevelViewModel> target, IEnumerable<DeviceOptionChoice> source)
        {
            target.Clear();
            foreach (var choice in source)
                target.Add(new NoiseLevelViewModel(Id(choice.Value)!,
                    choice.Argument is null ? Loc.Get(choice.LabelKey) : Loc.Format(choice.LabelKey, choice.Argument)));
        }
    }

    private string DescribeNoise(NoiseControlOption option)
    {
        string mode = Loc.Get($"NoiseMode_{option.Mode}");
        return option.LevelId is null ? mode : $"{mode} · {Text(option.ResourceKey, option.DisplayName)}";
    }

    private void ApplyEqualizer(DeviceState state, IDeviceProfile? profile, bool controlReady)
    {
        IsEqualizerAvailable = controlReady && EqualizerPresets.Count > 0;
        var eq = state.Equalizer?.Value;
        foreach (var preset in EqualizerPresets) preset.IsSelected = eq?.ActivePresetId == preset.Id;
        if (state.CustomEqualizers?.Value.FirstOrDefault(p => p.IsSelected) is { } custom)
        {
            // A fixed device curve (non-OPPO brands) carries no name of its own.
            EqualizerText = custom.Name.Length == 0 ? Loc.Get("Eq_DeviceCustom") : custom.Name;
        }
        else if (eq is null)
        {
            EqualizerText = string.Empty;
        }
        else
        {
            var preset = profile?.EqualizerPresets.FirstOrDefault(p => p.Id == eq.ActivePresetId);
            EqualizerText = preset is not null ? Text(preset.ResourceKey, preset.DisplayName) : Loc.Format("Eq_UnknownPreset", eq.RawPresetValue);
        }

        // The band values the device reported for the active preset (none: no curve is drawn). The
        // faders are the ten 31 Hz-16 kHz bands, so other layouts are shown but never written.
        EqualizerBands = eq?.Bands ?? [];
        CanEditEqualizerBands = IsReady && IsEqualizerAvailable && EqualizerBands.Count == 10
            && profile?.EqualizerPresets.FirstOrDefault(p => p.Id == eq?.ActivePresetId)?.EditableBands == true;
    }

    private void ApplyToggles(DeviceState state, bool controlReady)
    {
        foreach (var toggle in Toggles)
        {
            bool known = state.Toggles.TryGetValue(toggle.Toggle, out var value);
            toggle.IsKnown = known && controlReady;
            toggle.IsOn = known && value!.Value;
            toggle.IsPending = state.IsPending("toggle:" + toggle.Toggle);
        }
    }

    private string BuildToolTip()
    {
        if (!HasDevice) return "EncoDeck";
        var parts = new List<string> { $"{DeviceName} · {ConnectionText}" + (HasBridgeBadge ? " · BlueCaster" : string.Empty) };
        if (IsHeadphones)
        {
            if (Left.HasValue) parts.Add($"{Left.Label} {Left.LevelText}");
        }
        else if (Left.HasValue || Right.HasValue)
        {
            parts.Add($"{Left.Label} {Left.LevelText} · {Right.Label} {Right.LevelText}" + (Case.HasValue ? $" · {Case.Label} {Case.LevelText}" : string.Empty));
        }
        string text = string.Join("\n", parts);
        // Shell tooltips are limited to 127 characters.
        return text.Length > 120 ? text[..120] : text;
    }

    private static string DescribeFirmware(FirmwareInfo fw, IDeviceProfile? profile)
    {
        var parts = new List<string>();
        if (fw.Extra.TryGetValue("left", out var l)) parts.Add($"{Loc.Get("Battery_Left")} {l}");
        if (fw.Extra.TryGetValue("right", out var r)) parts.Add($"{Loc.Get("Battery_Right")} {r}");
        if (fw.Extra.TryGetValue("case", out var c)) parts.Add($"{Loc.Get("Battery_Case")} {c}");
        // Labelled, or the bare version numbers read like battery levels.
        // Sennheiser reports one device-wide version; other brands keep their existing Home layout.
        if (parts.Count == 0 && profile is EncoDeck.Protocol.Brands.Sennheiser.SennheiserProfile && !string.IsNullOrWhiteSpace(fw.Version)) parts.Add(fw.Version);
        return parts.Count == 0 ? string.Empty : $"{Loc.Get("Home_FirmwareLabel")}  {string.Join(" · ", parts)}";
    }

    /// <summary>Every version the earbuds reported: labelled per part, else the single version.</summary>
    private static string DescribeFirmwareVersion(FirmwareInfo fw)
    {
        var parts = new List<string>();
        if (fw.Extra.TryGetValue("left", out var l)) parts.Add($"{Loc.Get("Battery_Left")} {l}");
        if (fw.Extra.TryGetValue("right", out var r)) parts.Add($"{Loc.Get("Battery_Right")} {r}");
        if (fw.Extra.TryGetValue("case", out var c)) parts.Add($"{Loc.Get("Battery_Case")} {c}");
        if (parts.Count == 0 && !string.IsNullOrWhiteSpace(fw.Version)) parts.Add(fw.Version);
        return string.Join(" · ", parts);
    }

    public static string DescribeConnection(DeviceConnectionState state) => Loc.Get($"Connection_{state}");

    /// <summary>"LDAC · 990 kbps · 96 kHz" for the bridge's stream (what is known of it).</summary>
    internal static string DescribeBridge(BridgeAudioLink link)
    {
        var parts = new List<string>();
        if (link.Codec is { } codec) parts.Add(codec);
        if (link.BitrateKbps > 0) parts.Add($"{link.BitrateKbps} kbps");
        if (link.SampleRate > 0) parts.Add((link.SampleRate / 1000.0).ToString(link.SampleRate % 1000 == 0 ? "0" : "0.#", System.Globalization.CultureInfo.CurrentCulture) + " kHz");
        return parts.Count > 0 ? string.Join(" · ", parts) : "A2DP";
    }

    private static bool IsAllowed(CapabilitySupport support) => support == CapabilitySupport.Supported;

    /// <summary>
    /// Localized text for a profile resource key, or <paramref name="fallback"/> when the key is unknown.
    /// A key of the form <c>Name:argument</c> names a format string with one argument (e.g. <c>Eq_DevicePreset:6</c>).
    /// </summary>
    private static string Text(string key, string fallback)
    {
        int colon = key.IndexOf(':');
        string name = colon < 0 ? key : key[..colon];
        string value = Loc.Get(name);
        if (value == name) return fallback;
        return colon < 0 ? value : string.Format(System.Globalization.CultureInfo.CurrentCulture, value, key[(colon + 1)..]);
    }
}
