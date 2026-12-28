// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Devices;

namespace EncoDeck.Bluetooth.LeAudio;

/// <summary>Windows rendering is independent of any spatial mode reported by the headset.</summary>
public enum WindowsSpatialMode { Unavailable, Off, Sonic, SonicInactive, Other }

/// <summary>One active stereo output. Never fall back to the PC's default playback device.</summary>
public sealed class WindowsSpatialSound
{
    private const string InstanceKey = "System.Devices.DeviceInstanceId";
    private readonly SpatialAudioDeviceConfiguration? _config;

    private WindowsSpatialSound(string instanceId, SpatialAudioDeviceConfiguration? config)
    {
        EndpointId = WindowsAudioEndpointPlatform.ToMmDeviceId(instanceId);
        _config = config;
    }

    public string EndpointId { get; }

    public static async Task<WindowsSpatialSound?> OpenAsync(ulong address, CancellationToken ct)
    {
        var platform = new WindowsAudioEndpointPlatform();
        var endpoint = SelectOutput(await platform.GetRenderEndpointsAsync(ct).ConfigureAwait(false), address);
        if (endpoint is null) return null;

        // GetForDeviceId requires the render *interface* id. Passing the short MMDevice id used
        // by ms-settings can return an object that reports all spatial formats as unsupported.
        var devices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), [InstanceKey])
            .AsTask(ct).ConfigureAwait(false);
        var device = devices.FirstOrDefault(d => d.Properties.TryGetValue(InstanceKey, out var id)
            && string.Equals(id as string, endpoint.InstanceId, StringComparison.OrdinalIgnoreCase));
        return new WindowsSpatialSound(endpoint.InstanceId,
            device is null ? null : SpatialAudioDeviceConfiguration.GetForDeviceId(device.Id));
    }

    internal static AudioEndpointInfo? SelectOutput(IEnumerable<AudioEndpointInfo> endpoints, ulong address)
    {
        if (address == 0) return null;
        var matches = endpoints.Where(e => e is
            { Kind: AudioEndpointKind.ClassicA2dpRender, IsActive: true, IsStateKnown: true, IsDisabled: false }
            && e.BelongsTo(address)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public WindowsSpatialMode Mode
    {
        get
        {
            try
            {
                if (_config is null || !_config.IsSpatialAudioSupported) return WindowsSpatialMode.Unavailable;
                string sonic = SpatialAudioFormatSubtype.WindowsSonic;
                return Classify(_config.DefaultSpatialAudioFormat, _config.ActiveSpatialAudioFormat,
                    Guid.Parse(sonic), _config.IsSpatialAudioFormatSupported(sonic));
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                return WindowsSpatialMode.Unavailable;
            }
        }
    }

    internal static WindowsSpatialMode Classify(string? requested, string? active, Guid sonic, bool supported)
    {
        if (!Guid.TryParse(requested, out var preference) || !Guid.TryParse(active, out var current))
            return WindowsSpatialMode.Unavailable;
        if ((preference != Guid.Empty && preference != sonic) || (current != Guid.Empty && current != sonic))
            return WindowsSpatialMode.Other;
        if (preference == sonic)
            return current == sonic ? WindowsSpatialMode.Sonic : WindowsSpatialMode.SonicInactive;
        return supported && current == Guid.Empty ? WindowsSpatialMode.Off : WindowsSpatialMode.Unavailable;
    }

    public event Windows.Foundation.TypedEventHandler<SpatialAudioDeviceConfiguration, object> ConfigurationChanged
    {
        add { if (_config is not null) _config.ConfigurationChanged += value; }
        remove { if (_config is not null) _config.ConfigurationChanged -= value; }
    }

    public Task<bool> SetSonicAsync(bool enable, CancellationToken ct) =>
        TrySwitchAsync(enable, () => Mode, async () =>
        {
            if (_config is null) return false;
            var format = enable ? SpatialAudioFormatSubtype.WindowsSonic : Guid.Empty.ToString("B");
            var result = await _config.SetDefaultSpatialAudioFormatAsync(format).AsTask(ct);
            return result.Status == SetDefaultSpatialAudioFormatStatus.Succeeded;
        }, ct);

    internal static async Task<bool> TrySwitchAsync(bool enable, Func<WindowsSpatialMode> read, Func<Task<bool>> write, CancellationToken ct)
    {
        // Recheck at click time. A switch to Dolby/DTS in Settings must never be overwritten.
        ct.ThrowIfCancellationRequested();
        var before = read();
        if (enable ? before != WindowsSpatialMode.Off : before is not (WindowsSpatialMode.Sonic or WindowsSpatialMode.SonicInactive))
            return false;
        if (!await write()) return false;
        for (int i = 0; i < 4; i++)
        {
            if (i > 0) await Task.Delay(150, ct);
            var after = read();
            if (enable ? after is WindowsSpatialMode.Sonic or WindowsSpatialMode.SonicInactive : after == WindowsSpatialMode.Off)
                return true;
            if (after == WindowsSpatialMode.Other) return false;
        }
        return false;
    }
}
