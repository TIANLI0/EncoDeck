// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using EncoDeck.Bluetooth.LeAudio;
using EncoDeck.Core.Devices;
using EncoDeck.Protocol.Brands.Huawei;
using Windows.Media.Audio;

namespace EncoDeck.App.ViewModels;

public sealed partial class FeaturesViewModel
{
    // #25: Pro 3 supports phone-rendered spatial audio. Use the PC renderer unless the
    // earbuds actually answer the independent mode query. Never synthesize an earbud mode.
    public bool OfferWindowsSpatialSound => State.Profile is HuaweiDeviceProfile
        { IsFreeBudsPro3: true, SpatialConfirmed: false };

    private WindowsSpatialSound? _output;
    private (string Id, ulong Address)? _outputTarget;
    private CancellationTokenSource? _outputLifetime;
    private bool _wasReady;
    public WindowsSpatialMode WindowsMode { get; private set; }
    public bool WindowsSpatialBusy { get; private set; }
    public bool WindowsSpatialFailed { get; private set; }
    public string? WindowsSpatialEndpoint => _outputTarget == OutputTarget ? _output?.EndpointId : null;

    private (string Id, ulong Address)? OutputTarget => State is
        { Profile: HuaweiDeviceProfile { IsFreeBudsPro3: true, SpatialConfirmed: false }, Device: { } d } s
        && s.Connection.IsLinkUp() && d.Address.Value != 0 ? (d.DeviceId, d.Address.Value) : null;

    public void UpdateWindowsSpatial(bool refresh = false)
    {
        var target = OutputTarget;
        bool retry = target is not null && IsReady && !_wasReady && WindowsMode == WindowsSpatialMode.Unavailable;
        _wasReady = IsReady;
        if (target == _outputTarget && ((!refresh && !retry) || WindowsSpatialBusy)) return;
        _outputLifetime?.Cancel();
        _outputLifetime?.Dispose();
        _outputLifetime = null;
        if (_output is not null)
        {
            try { _output.ConfigurationChanged -= OnSpatialChanged; }
            catch (Exception ex) when (IsAudioError(ex)) { }
        }
        _output = null;
        _outputTarget = target;
        WindowsMode = WindowsSpatialMode.Unavailable;
        WindowsSpatialFailed = WindowsSpatialBusy = false;
        if (target is not { } device) return;
        _outputLifetime = new CancellationTokenSource();
        _ = LoadWindowsSpatialAsync(device.Address, _outputLifetime.Token);
    }

    private async Task LoadWindowsSpatialAsync(ulong address, CancellationToken ct)
    {
        WindowsSpatialBusy = true;
        try
        {
            // The A2DP endpoint can arrive a little after the Bluetooth connection.
            var output = await WindowsSpatialSound.OpenAsync(address, ct);
            if (output is null || output.Mode == WindowsSpatialMode.Unavailable)
            {
                await Task.Delay(800, ct);
                output = await WindowsSpatialSound.OpenAsync(address, ct);
            }
            if (ct.IsCancellationRequested || _outputTarget != OutputTarget) return;
            _output = output;
            if (output is not null)
            {
                WindowsMode = output.Mode;
                output.ConfigurationChanged += OnSpatialChanged;
            }
        }
        catch (Exception ex) when (IsAudioError(ex)) { }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                WindowsSpatialBusy = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void OnSpatialChanged(SpatialAudioDeviceConfiguration sender, object args) =>
        _dispatcher.TryEnqueue(() =>
        {
            if (_output is null || _outputTarget != OutputTarget || WindowsSpatialBusy) return;
            WindowsMode = _output.Mode;
            WindowsSpatialFailed = false;
            Changed?.Invoke(this, EventArgs.Empty);
        });

    public async Task SetWindowsSonicAsync(bool enabled)
    {
        if (WindowsSpatialBusy || _output is not { } output || _outputLifetime is null || _outputTarget != OutputTarget) return;
        var ct = _outputLifetime.Token;
        WindowsSpatialBusy = true;
        WindowsSpatialFailed = false;
        Changed?.Invoke(this, EventArgs.Empty);
        bool success = false;
        try
        {
            success = await output.SetSonicAsync(enabled, ct);
        }
        catch (Exception ex) when (IsAudioError(ex)) { }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                WindowsMode = output.Mode;
                WindowsSpatialFailed = !success;
                WindowsSpatialBusy = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private static bool IsAudioError(Exception ex) =>
        ex is COMException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OperationCanceledException;
}
