// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Bluetooth;
using EncoDeck.Bluetooth.Discovery;
using EncoDeck.Bluetooth.Rfcomm;
using EncoDeck.Core.Notifications;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Platform.A2dpBridge;
using EncoDeck.Platform.Cache;
using EncoDeck.Platform.Health;
using EncoDeck.Platform.LeAudioSync;
using EncoDeck.Platform.Logging;
using EncoDeck.Platform.Packaging;
using EncoDeck.Platform.Paths;
using EncoDeck.Platform.Resources;
using EncoDeck.Platform.Settings;
using EncoDeck.Platform.Startup;
using EncoDeck.Platform.Updates;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Oppo.Models;
using Microsoft.Extensions.Logging;

namespace EncoDeck.App.Services;

/// <summary>
/// Owns the long-lived, UI-independent services. Created once at start-up and disposed on exit.
/// There is deliberately no fake/demo device here: the app only ever shows real device state.
/// </summary>
public sealed class AppHost : IAsyncDisposable
{
    private AppHost(AppPaths paths, JsonFileLoggerProvider fileLog, ILoggerFactory loggers, ISettingsStore settings, IDeviceStateStore store, IDeviceManager devices, DeviceStateCache cache, FileDeviceResourceProvider resources)
    {
        Resources = resources;
        ResourceClient = new EncoApiResourceClient(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(60) }, resources.DownloadRoot, resources.Invalidate);
        ResourceSync = new DeviceResourceSync(store, ResourceClient, loggers.CreateLogger<DeviceResourceSync>());
        Updates = new UpdateManager(
            new GitHubUpdateClient(new HttpClient(), paths.UpdatesDirectory, SemanticVersion.FromAssembly(typeof(AppHost).Assembly)),
            settings, Path.Combine(paths.UpdatesDirectory, "last-check.txt"), loggers.CreateLogger<UpdateManager>());
        StoreUpdates = new StoreUpdateService(loggers.CreateLogger<StoreUpdateService>());
        Bridge = new A2dpBridgeCompanion(Path.Combine(paths.Root, "Components"), store, settings, loggers.CreateLogger<A2dpBridgeCompanion>());
        LeAudioSync = new LeAudioSyncCompanion(store, settings, loggers.CreateLogger<LeAudioSyncCompanion>());
        LeAudioCodec = new LeAudioCodecCompanion(LeAudioSync, settings, loggers.CreateLogger<LeAudioCodecCompanion>());
        WindowsCodec = new WindowsCodecCompanion(paths.Root, store, loggers.CreateLogger<WindowsCodecCompanion>());
        A2dpDriver = new A2dpDriverCompanion(store, loggers.CreateLogger<A2dpDriverCompanion>());
        LeAudioTransport = new LeAudioTransportKeeper(store, devices, loggers.CreateLogger<LeAudioTransportKeeper>());
        SpineHealth = new SpineHealthSync(store, settings, devices.ReadSpineHistoryAsync, Path.Combine(paths.Root, "neck-health.dat"));
        if (devices is DeviceManager manager)
        {
            manager.BridgeConnector = new A2dpBridgeChannelConnector(() => Bridge.Monitor, loggers.CreateLogger<A2dpBridgeChannelConnector>());
            // Earbuds paired with the bridge's adapter alone are unknown to Windows: list them from the bridge's profiles.
            var bridge = Bridge;
            manager.BridgeLinks = bridge;
            bridge.Changed += (_, _) => manager.SetBridgeDevices(BridgeDeviceMatch.Devices(bridge.Status)
                .Select(d => new PairedDevice(d.Identity, d.IsStreaming, PairedDevice.AudioVideoMajorClass)).ToArray());
        }
        Paths = paths;
        FileLog = fileLog;
        Loggers = loggers;
        Settings = settings;
        Store = store;
        Devices = devices;
        Cache = cache;
    }

    public AppPaths Paths { get; }

    public JsonFileLoggerProvider FileLog { get; }

    public ILoggerFactory Loggers { get; }

    public ISettingsStore Settings { get; }

    public IDeviceStateStore Store { get; }

    public IDeviceManager Devices { get; }

    public DeviceStateCache Cache { get; }

    public FileDeviceResourceProvider Resources { get; }

    private EncoApiResourceClient ResourceClient { get; }
    public DeviceResourceSync ResourceSync { get; }

    /// <summary>GitHub Releases check and background download; installs only when the user asks.</summary>
    public UpdateManager Updates { get; }

    /// <summary>Store updates for the MSIX build (see <see cref="PackageIdentity"/>).</summary>
    public StoreUpdateService StoreUpdates { get; }

    /// <summary>BlueCaster: the optional component, its core and the "connected through the bridge" state.</summary>
    public A2dpBridgeCompanion Bridge { get; internal set; }

    /// <summary>Labs: keeps LE Audio earbuds' left and right channels aligned on Intel offload PCs.</summary>
    public LeAudioSyncCompanion LeAudioSync { get; }

    /// <summary>Labs: the LE Audio bitrate / transport choice and the link it produced.</summary>
    public LeAudioCodecCompanion LeAudioCodec { get; }

    /// <summary>The A2DP codec Windows logs, shown instead of the earbuds' report once authorized.</summary>
    public WindowsCodecCompanion WindowsCodec { get; }

    /// <summary>Which driver carries the active device's A2DP: the LHDC component's replaces Windows' (and its log).</summary>
    public A2dpDriverCompanion A2dpDriver { get; }

    /// <summary>Puts earbuds switched to LC3 back on LC3 after they lost it (EncoDeck restarted, sleep, case closed).</summary>
    public LeAudioTransportKeeper LeAudioTransport { get; }
    private SpineHealthSync SpineHealth { get; }

    public StartupRegistration Startup { get; } = new();

    public ConnectionPopupPolicy PopupPolicy { get; } = new();

    public LowBatteryMonitor LowBattery { get; } = new();

    /// <param name="logDirectory">Where to write the log (diagnostics runs keep the user's log clean).</param>
    public static AppHost Create(string? logDirectory = null, string? rootOverride = null)
    {
        var paths = new AppPaths(rootOverride);
        paths.EnsureCreated();
        var fileLog = new JsonFileLoggerProvider(logDirectory ?? paths.LogDirectory, LogLevel.Information);
        var loggers = LoggerFactory.Create(builder =>
        {
            // Avoid formatting Debug messages when the only release sink writes Information and up.
#if DEBUG
            builder.SetMinimumLevel(LogLevel.Debug);
#else
            builder.SetMinimumLevel(LogLevel.Information);
#endif
            builder.AddProvider(fileLog);
#if DEBUG
            builder.AddDebug();
#endif
        });

        var settings = new JsonSettingsStore(paths.SettingsFile, loggers.CreateLogger<JsonSettingsStore>());
        var store = new DeviceStateStore();
        var cache = new DeviceStateCache(paths.DeviceCacheFile, store, loggers.CreateLogger<DeviceStateCache>());
        var registry = new DeviceProfileRegistry(BuiltInProfiles.Create());
        EncoDeck.Bluetooth.LeAudio.LeAudioOnlyDevices.Configure(Path.Combine(paths.Root, "le-audio-devices.json"));
        var devices = new DeviceManager(
            registry,
            store,
            new RfcommChannelConnector(registry, loggers.CreateLogger<RfcommChannelConnector>()),
            preferredDeviceId: () => settings.Current.PreferredDeviceId,
            // Experimental MOONDROP, AKG Hybrid, vivo and EDIFIER settings remain opt-in and read this preference dynamically.
            allowExperimental: () => EncoDeck.App.ViewModels.FeaturesViewModel.OffersExperimental(store.Current.Profile) && settings.Current.EnableExperimentalFeatures,
            loggers,
            trace: new RawProtocolLog(loggers.CreateLogger("EncoDeck.Protocol.Raw"), () => settings.Current.RawProtocolLogging),
            disconnected: new SettingsDisconnectedDevices(settings));

        loggers.CreateLogger<AppHost>().LogInformation(
            "EncoDeck {Version} starting on {OS}",
            SemanticVersion.FromAssembly(typeof(AppHost).Assembly),
            Environment.OSVersion.VersionString);
        var resources = new FileDeviceResourceProvider(
            Path.Combine(paths.Root, "Resources"),
            Path.Combine(AppContext.BaseDirectory, "Resources", "packs"),
            loggers.CreateLogger<FileDeviceResourceProvider>());
        return new AppHost(paths, fileLog, loggers, settings, store, devices, cache, resources);
    }

    public void Start()
    {
        Cache.Start();
        Resources.StartWatching();
        ResourceSync.Start();
        SpineHealth.Start();
        Devices.Start();
        Bridge.Start();
        LeAudioSync.Start();
        LeAudioCodec.Start();
        WindowsCodec.Start();
        A2dpDriver.Start();
        LeAudioTransport.Start();
        // The Store updates the MSIX build; GitHub Releases are for the installer build only.
        if (!PackageIdentity.IsPackaged) Updates.Start();
    }

    public async ValueTask DisposeAsync()
    {
        // EncoDeck's own LE Audio stream goes before the control channel: closing control ends the earbuds' Classic
        // link and they drop LE with it, and an LE link dropped mid-stream can leave Windows' LE Audio output unusable
        // ("device in use") until Bluetooth restarts (Enco X4 on Intel). Give Windows a moment to close the stream.
        LeAudioTransport.Dispose();
        await SpineHealth.DisposeAsync();
        bool streaming = LeAudioSync.Guard.Status.State is not (LeAudioSyncState.Off or LeAudioSyncState.Unsupported or LeAudioSyncState.WaitingForDevice);
        await LeAudioSync.DisposeAsync();
        if (streaming) await Task.Delay(500);
        await Devices.DisposeAsync();
        await Bridge.DisposeAsync();
        LeAudioCodec.Dispose();
        WindowsCodec.Dispose();
        A2dpDriver.Dispose();
        await ResourceSync.DisposeAsync();
        await Updates.DisposeAsync();
        ResourceClient.Dispose();
        Cache.Dispose();
        Resources.Dispose();
        Loggers.Dispose();
        FileLog.Dispose();
    }
}

/// <summary>Keeps the devices disconnected in EncoDeck in the settings file, so they stay left alone after a restart.</summary>
internal sealed class SettingsDisconnectedDevices(ISettingsStore settings) : IUserDisconnectedDevices
{
    public bool Contains(string deviceId) =>
        settings.Current.DisconnectedDeviceIds?.Contains(deviceId, StringComparer.OrdinalIgnoreCase) == true;

    public void Set(string deviceId, bool disconnected)
    {
        if (Contains(deviceId) == disconnected) return;
        settings.Update(s =>
        {
            var ids = (s.DisconnectedDeviceIds ?? []).Where(id => !string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase));
            return s with { DisconnectedDeviceIds = (disconnected ? ids.Append(deviceId) : ids).ToArray() };
        });
    }
}
