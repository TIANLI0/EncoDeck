// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using EncoDeck.Protocol.Brands.Qcy;
using EncoDeck.Protocol.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace EncoDeck.Bluetooth.Gatt;

/// <summary>
/// Multiplexed QCY byte channel over the companion BLE GATT service (0xA001). TX micro-frames select
/// reads of characteristics 0x0007 / 0x0008 / 0x1002 or writes to 0x1001; RX micro-frames carry the raw
/// characteristic bytes back to the controller.
/// </summary>
internal sealed class QcyGattByteChannel : IDuplexByteChannel
{
    private static readonly Guid WriteCharacteristicId = new("00001001-0000-1000-8000-00805f9b34fb");
    private static readonly Guid StateCharacteristicId = new("00001002-0000-1000-8000-00805f9b34fb");
    private static readonly Guid FirmwareCharacteristicId = new("00000007-0000-1000-8000-00805f9b34fb");
    private static readonly Guid BatteryCharacteristicId = new("00000008-0000-1000-8000-00805f9b34fb");
    private static readonly TimeSpan ScanWindow = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ScanGrace = TimeSpan.FromMilliseconds(1500);

    private readonly BluetoothLEDevice _device;
    private readonly GattDeviceService _service;
    private readonly GattCharacteristic _write;
    private readonly GattCharacteristic _state;
    private readonly GattCharacteristic _firmware;
    private readonly GattCharacteristic _battery;
    private readonly GattWriteOption _writeOption;
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private readonly List<byte> _tx = [];
    private readonly GattChannelLifecycle _lifecycle;
    private byte[]? _pending;
    private int _offset;
    private int _disposed;

    private QcyGattByteChannel(BluetoothLEDevice device, GattDeviceService service,
        GattCharacteristic write, GattCharacteristic state, GattCharacteristic firmware, GattCharacteristic battery)
    {
        _device = device;
        _service = service;
        _write = write;
        _state = state;
        _firmware = firmware;
        _battery = battery;
        _lifecycle = new GattChannelLifecycle(ReleaseResources);
        _writeOption = write.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write)
            ? GattWriteOption.WriteWithResponse
            : GattWriteOption.WriteWithoutResponse;
        state.ValueChanged += OnValueChanged;
        battery.ValueChanged += OnValueChanged;
        device.ConnectionStatusChanged += OnConnectionStatusChanged;
    }

    public string Description => "QCY GATT";

    /// <summary>The advertised companion name matches the paired name or the paired name followed by "APP".</summary>
    internal static bool CompanionNameMatches(string classicName, string? advertisedName)
    {
        string expected = QcyCrosskyC50sProfile.NormalizeName(classicName);
        string actual = QcyCrosskyC50sProfile.NormalizeName(advertisedName);
        return expected.Length > 0 && (actual == expected || actual == expected + "app");
    }

    /// <summary>
    /// Selects the single advertiser whose name matches the paired device, ignoring service UUIDs
    /// (the C50S advertises 0xFEE8, not 0xA001). Returns null with the match count when 0 or more than 1 match.
    /// </summary>
    internal static (LeTarget? Target, int Count) SelectCompanion(string classicName, IEnumerable<LeAdvertisement> advertisements)
    {
        var matches = advertisements
            .Where(a => CompanionNameMatches(classicName, a.Name))
            .Select(a => a.Target)
            .Distinct()
            .ToArray();
        return (matches.Length == 1 ? matches[0] : null, matches.Length);
    }

    /// <summary>
    /// Parses complete TX micro-frames from a buffered write. Invalid headers or lengths are dropped
    /// one byte at a time so a later valid frame can resynchronize; <paramref name="consumed"/> excludes
    /// a trailing partial frame, which the caller keeps for the next write.
    /// </summary>
    internal static IReadOnlyList<QcyFrame> ParseTxFrames(ReadOnlySpan<byte> data, out int consumed, out bool hadInvalidBytes)
    {
        var frames = new List<QcyFrame>();
        hadInvalidBytes = false;
        int offset = 0;
        while (offset < data.Length)
        {
            if (data.Length - offset < 2) break;
            byte kind = data[offset];
            int length = data[offset + 1];
            bool valid = kind switch
            {
                QcyFrameCodec.FirmwareKind or QcyFrameCodec.BatteryKind or QcyFrameCodec.StateKind => length == 0,
                QcyFrameCodec.WriteKind => length is > 0 and <= QcyFrameCodec.MaxWritePayload,
                _ => false,
            };
            if (!valid)
            {
                hadInvalidBytes = true;
                offset++;
                continue;
            }
            int total = 2 + length;
            if (data.Length - offset < total) break;
            byte[] payload = data.Slice(offset + 2, length).ToArray();
            frames.Add(new QcyFrame(kind, payload));
            offset += total;
        }
        consumed = offset;
        return frames;
    }

    internal static async Task<ChannelOpenResult> OpenAsync(ulong classicAddress, string? classicName, CancellationToken cancellationToken)
    {
        if (LeCompanionCache.Shared.TryGet(classicAddress, out var cached))
        {
            var (cachedResult, _) = await OpenAtAsync(cached, classicName, cancellationToken).ConfigureAwait(false);
            if (cachedResult.Status == ChannelOpenStatus.Opened) return cachedResult;
            LeCompanionCache.Shared.Forget(classicAddress);
            if (!IsMissingEndpoint(cachedResult.Status)) return cachedResult;
        }

        DeviceInformation? unpaired = null;
        int unpairedCount = 0;
        try
        {
            (unpaired, unpairedCount) = await FindUnpairedCompanionAsync(classicName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Device enumeration failed; fall back to an active scan.
        }
        if (unpairedCount > 1)
            return ChannelOpenResult.Failed(ChannelOpenStatus.ControlEndpointNotFound,
                $"QCY BLE companion is ambiguous: {unpairedCount} unpaired devices matched the device name.");
        if (unpaired is not null)
        {
            var (opened, target) = await OpenAtAsync(null, classicName, cancellationToken, deviceId: unpaired.Id).ConfigureAwait(false);
            if (opened.Status == ChannelOpenStatus.Opened)
            {
                if (target is { } remembered) LeCompanionCache.Shared.Remember(classicAddress, remembered);
                return opened;
            }
            if (!IsMissingEndpoint(opened.Status)) return opened;
        }

        var advertisements = await ScanAsync(classicName, cancellationToken).ConfigureAwait(false);
        var (scanTarget, count) = SelectCompanion(classicName ?? "", advertisements);
        if (count > 1)
            return ChannelOpenResult.Failed(ChannelOpenStatus.ControlEndpointNotFound,
                $"QCY BLE companion is ambiguous: {count} advertisers matched the device name.");
        if (scanTarget is not null)
        {
            var (companion, _) = await OpenAtAsync(scanTarget, classicName, cancellationToken).ConfigureAwait(false);
            if (companion.Status == ChannelOpenStatus.Opened)
            {
                LeCompanionCache.Shared.Remember(classicAddress, scanTarget);
                return companion;
            }
            if (!IsMissingEndpoint(companion.Status)) return companion;
        }

        // Only after the cached name lookup and active scan found no usable endpoint does the
        // classic address get its bounded attempt.
        ChannelOpenResult classic;
        using (var cap = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            cap.CancelAfter(LeCompanionResolver.ClassicAttemptCap);
            try
            {
                var (classicResult, _) = await OpenAtAsync(null, classicName, cap.Token, classicAddress).ConfigureAwait(false);
                classic = classicResult;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                classic = ChannelOpenResult.Failed(ChannelOpenStatus.ConnectFailed, "QCY GATT classic-address attempt timed out.");
            }
        }
        return classic;
    }

    private static bool IsMissingEndpoint(ChannelOpenStatus status) =>
        status is ChannelOpenStatus.ControlEndpointNotFound or ChannelOpenStatus.ServiceNotFound
            or ChannelOpenStatus.DeviceUnreachable or ChannelOpenStatus.ConnectFailed;

    private static async Task<(DeviceInformation? Device, int Count)> FindUnpairedCompanionAsync(string? classicName, CancellationToken ct)
    {
        var matches = new Dictionary<string, DeviceInformation>(StringComparer.Ordinal);
        var gate = new object();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        using var grace = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        bool graceStarted = false;
        var watcher = DeviceInformation.CreateWatcher(
            BluetoothLEDevice.GetDeviceSelectorFromPairingState(false),
            [],
            DeviceInformationKind.AssociationEndpoint);
        void Added(DeviceWatcher sender, DeviceInformation info)
        {
            if (!CompanionNameMatches(classicName ?? "", info.Name)) return;
            bool startGrace = false;
            lock (gate)
            {
                matches[info.Id] = info;
                if (!graceStarted)
                {
                    graceStarted = true;
                    startGrace = true;
                }
            }
            if (startGrace)
            {
                try { if (!grace.IsCancellationRequested) grace.CancelAfter(TimeSpan.FromMilliseconds(500)); }
                catch (ObjectDisposedException) { }
            }
        }
        void Completed(DeviceWatcher sender, object args)
        {
            try { if (!grace.IsCancellationRequested) grace.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        watcher.Added += Added;
        watcher.EnumerationCompleted += Completed;
        watcher.Stopped += Completed;
        try
        {
            watcher.Start();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, grace.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
        finally
        {
            watcher.Added -= Added;
            watcher.EnumerationCompleted -= Completed;
            watcher.Stopped -= Completed;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
        }
        lock (gate)
            return (matches.Count == 1 ? matches.Values.First() : null, matches.Count);
    }

    private static async Task<(ChannelOpenResult Result, LeTarget? Opened)> OpenAtAsync(
        LeTarget? target, string? expectedName, CancellationToken cancellationToken, ulong classicAddress = 0, string? deviceId = null)
    {
        BluetoothLEDevice? device = null;
        GattDeviceService? service = null;
        QcyGattByteChannel? channel = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            LeTarget? openedTarget = target;
            if (deviceId is not null)
            {
                device = await BluetoothLEDevice.FromIdAsync(deviceId).AsTask(timeout.Token).ConfigureAwait(false);
                if (device is null)
                    return (ChannelOpenResult.Failed(ChannelOpenStatus.ControlEndpointNotFound, "QCY BLE companion not found."), null);
                openedTarget = new LeTarget(device.BluetoothAddress, device.BluetoothAddressType == BluetoothAddressType.Random);
            }
            else if (target is not null)
            {
                device = await BluetoothLEDevice.FromBluetoothAddressAsync(target.Address,
                    target.IsRandom ? BluetoothAddressType.Random : BluetoothAddressType.Public).AsTask(timeout.Token).ConfigureAwait(false);
                if (device is null)
                    return (ChannelOpenResult.Failed(ChannelOpenStatus.ControlEndpointNotFound, "QCY BLE companion not found."), null);
                openedTarget = new LeTarget(device.BluetoothAddress, device.BluetoothAddressType == BluetoothAddressType.Random);
            }
            else
            {
                string? id = await DiscoverEndpointAsync(classicAddress, timeout.Token).ConfigureAwait(false);
                device = id is not null
                    ? await BluetoothLEDevice.FromIdAsync(id).AsTask(timeout.Token).ConfigureAwait(false)
                    : await BluetoothLEDevice.FromBluetoothAddressAsync(classicAddress).AsTask(timeout.Token).ConfigureAwait(false);
                if (device is null)
                    return (ChannelOpenResult.Failed(ChannelOpenStatus.ControlEndpointNotFound, "QCY GATT endpoint not found at the selected address."), null);
            }
            if (openedTarget is not null && !string.IsNullOrEmpty(device.Name)
                && !CompanionNameMatches(expectedName ?? "", device.Name))
                return (ChannelOpenResult.Failed(ChannelOpenStatus.ServiceNotFound, "QCY BLE companion reports a different name."), null);
            if (await device.RequestAccessAsync().AsTask(timeout.Token).ConfigureAwait(false) != DeviceAccessStatus.Allowed)
                return (ChannelOpenResult.Failed(ChannelOpenStatus.AccessDenied, "QCY GATT access denied."), null);

            service = await FindServiceAsync(device, timeout.Token).ConfigureAwait(false);
            if (service is null)
                return (ChannelOpenResult.Failed(ChannelOpenStatus.ServiceNotFound, "QCY GATT service 0xA001 not found."), null);
            var characteristics = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(timeout.Token).ConfigureAwait(false);
            if (characteristics.Status != GattCommunicationStatus.Success)
                return (ChannelOpenResult.Failed(ChannelOpenStatus.ConnectFailed, $"QCY GATT characteristics: {characteristics.Status}"), null);
            var write = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == WriteCharacteristicId);
            var state = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == StateCharacteristicId);
            var firmware = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == FirmwareCharacteristicId);
            var battery = characteristics.Characteristics.FirstOrDefault(c => c.Uuid == BatteryCharacteristicId);
            const GattCharacteristicProperties writable = GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse;
            static bool Readable(GattCharacteristic? characteristic) =>
                characteristic is not null && characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read);
            if (write is null || (write.CharacteristicProperties & writable) == 0
                || !Readable(state) || !Readable(firmware) || !Readable(battery))
                return (ChannelOpenResult.Failed(ChannelOpenStatus.ServiceNotFound, "QCY GATT characteristics are missing."), null);

            channel = new QcyGattByteChannel(device, service, write, state!, firmware!, battery!);
            device = null;
            service = null;
            await SubscribeNotifyAsync(state!, timeout.Token).ConfigureAwait(false);
            await SubscribeNotifyAsync(battery!, timeout.Token).ConfigureAwait(false);
            if (channel._device.ConnectionStatus != BluetoothConnectionStatus.Connected)
                return (ChannelOpenResult.Failed(ChannelOpenStatus.DeviceUnreachable, "QCY disconnected during setup."), null);
            var result = new ChannelOpenResult(ChannelOpenStatus.Opened, channel, QcyCrosskyC50sProfile.GattServiceId, null);
            channel = null;
            return (result, openedTarget);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (ChannelOpenResult.Failed(ChannelOpenStatus.ConnectFailed, "QCY GATT connection timed out."), null);
        }
        catch (UnauthorizedAccessException)
        {
            return (ChannelOpenResult.Failed(ChannelOpenStatus.AccessDenied, "QCY GATT access denied."), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (ChannelOpenResult.Failed(ChannelOpenStatus.ConnectFailed, $"QCY GATT: 0x{ex.HResult:X8}"), null);
        }
        finally
        {
            if (channel is not null) await channel.DisposeAsync().ConfigureAwait(false);
            service?.Dispose();
            device?.Dispose();
        }
    }

    private static async Task<GattDeviceService?> FindServiceAsync(BluetoothLEDevice device, CancellationToken ct)
    {
        // Another client may just have released the peripheral: GetGattServicesForUuidAsync can report
        // Unreachable once while the full service list already answers, so fall back and retry once.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0) await Task.Delay(200, ct).ConfigureAwait(false);
            try
            {
                var byUuid = await device.GetGattServicesForUuidAsync(QcyCrosskyC50sProfile.GattServiceId, BluetoothCacheMode.Uncached)
                    .AsTask(ct).ConfigureAwait(false);
                if (TakeService(byUuid) is { } service) return service;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
            }
            try
            {
                var all = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(ct).ConfigureAwait(false);
                if (TakeService(all) is { } found) return found;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
            }
        }
        return null;
    }

    private static GattDeviceService? TakeService(GattDeviceServicesResult result)
    {
        GattDeviceService? found = null;
        foreach (var candidate in result.Services)
        {
            if (result.Status == GattCommunicationStatus.Success && candidate.Uuid == QcyCrosskyC50sProfile.GattServiceId && found is null)
                found = candidate;
            else
                candidate.Dispose();
        }
        return found;
    }

    private static async Task SubscribeNotifyAsync(GattCharacteristic characteristic, CancellationToken ct)
    {
        try
        {
            if (!characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)) return;
            await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify)
                .AsTask(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Notifications are optional: every setting is read back explicitly over the characteristic.
        }
    }

    private static async Task<IReadOnlyList<LeAdvertisement>> ScanAsync(string? classicName, CancellationToken cancellationToken)
    {
        var seen = new Dictionary<(ulong, bool), (string? Name, HashSet<Guid> Services)>();
        var gate = new object();
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var grace = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, grace.Token);
        deadline.CancelAfter(ScanWindow);
        bool graceStarted = false;
        void Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            bool startGrace = false;
            var key = (args.BluetoothAddress, args.BluetoothAddressType == BluetoothAddressType.Random);
            lock (gate)
            {
                var entry = seen.TryGetValue(key, out var known) ? known : (null, []);
                if (!string.IsNullOrEmpty(args.Advertisement.LocalName)) entry.Name = args.Advertisement.LocalName;
                foreach (var uuid in args.Advertisement.ServiceUuids) entry.Services.Add(uuid);
                seen[key] = entry;
                if (!graceStarted && !deadline.IsCancellationRequested && CompanionNameMatches(classicName ?? "", entry.Name))
                {
                    graceStarted = true;
                    startGrace = true;
                }
            }
            if (startGrace)
            {
                try
                {
                    // The first match replaces the initial discovery deadline with the full grace window.
                    deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                }
                catch (ObjectDisposedException)
                {
                }
                try
                {
                    if (!grace.IsCancellationRequested) grace.CancelAfter(ScanGrace);
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
        watcher.Received += Received;
        try
        {
            watcher.Start();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }
        }
        finally
        {
            watcher.Received -= Received;
            if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started) watcher.Stop();
        }
        lock (gate)
            return seen.Select(e => new LeAdvertisement(new(e.Key.Item1, e.Key.Item2), e.Value.Name, e.Value.Services.ToArray())).ToArray();
    }

    private static async Task<string?> DiscoverEndpointAsync(ulong address, CancellationToken cancellationToken)
    {
        var found = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = DeviceInformation.CreateWatcher(
            BluetoothLEDevice.GetDeviceSelectorFromBluetoothAddress(address, BluetoothAddressType.Public),
            [], DeviceInformationKind.AssociationEndpoint);
        void Added(DeviceWatcher sender, DeviceInformation info) => found.TrySetResult(info.Id);
        void Stopped(DeviceWatcher sender, object args) => found.TrySetResult(null);
        watcher.Added += Added;
        watcher.Stopped += Stopped;
        try
        {
            watcher.Start();
            return await found.Task.WaitAsync(TimeSpan.FromSeconds(6), cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException) { return null; }
        finally
        {
            watcher.Added -= Added;
            watcher.Stopped -= Stopped;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
        }
    }

    private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        var value = args.CharacteristicValue;
        if (value.Length == 0 || value.Length > byte.MaxValue) return;
        byte kind = sender.Uuid == StateCharacteristicId ? QcyFrameCodec.StateNotifyKind
            : sender.Uuid == BatteryCharacteristicId ? QcyFrameCodec.BatteryNotifyKind
            : (byte)0;
        if (kind == 0) return;
        _incoming.Writer.TryWrite(QcyFrameCodec.Frame(kind, value.ToArray()));
    }

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected) _incoming.Writer.TryComplete();
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (buffer.IsEmpty) return 0;
        while (_pending is null)
        {
            if (!await _incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false)) return 0;
            if (!_incoming.Reader.TryRead(out _pending) || _pending.Length == 0) _pending = null;
            _offset = 0;
        }
        int count = Math.Min(buffer.Length, _pending.Length - _offset);
        _pending.AsMemory(_offset, count).CopyTo(buffer);
        _offset += count;
        if (_offset == _pending.Length) _pending = null;
        return count;
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (data.IsEmpty) return;
        if (!await _lifecycle.EnterAsync(cancellationToken).ConfigureAwait(false))
            throw new IOException("QCY GATT channel is closing.");
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifecycle.LifetimeToken);
            var token = linked.Token;
            for (int i = 0; i < data.Length; i++) _tx.Add(data.Span[i]);
            var operations = ParseTxFrames(_tx.ToArray(), out int consumed, out bool hadInvalidBytes);
            if (hadInvalidBytes)
            {
                _tx.Clear();
                throw new IOException("QCY GATT TX stream contains an invalid micro-frame.");
            }
            if (consumed > 0) _tx.RemoveRange(0, consumed);

            foreach (var frame in operations)
            {
                switch (frame.Kind)
                {
                    case QcyFrameCodec.FirmwareKind:
                        await ReadAndEnqueueAsync(_firmware, frame.Kind, token).ConfigureAwait(false);
                        break;
                    case QcyFrameCodec.BatteryKind:
                        await ReadAndEnqueueAsync(_battery, frame.Kind, token).ConfigureAwait(false);
                        break;
                    case QcyFrameCodec.StateKind:
                        await ReadAndEnqueueAsync(_state, frame.Kind, token).ConfigureAwait(false);
                        break;
                    case QcyFrameCodec.WriteKind:
                        await WriteCharacteristicAsync(frame.Payload, token).ConfigureAwait(false);
                        break;
                }
            }
        }
        finally
        {
            await _lifecycle.ExitAsync().ConfigureAwait(false);
        }
    }

    private async Task ReadAndEnqueueAsync(GattCharacteristic characteristic, byte kind, CancellationToken ct)
    {
        var result = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct).ConfigureAwait(false);
        if (result.Status != GattCommunicationStatus.Success)
            throw new IOException($"QCY GATT read 0x{kind:X2} failed: {result.Status}");
        var value = result.Value;
        if (value.Length > byte.MaxValue)
            throw new IOException($"QCY GATT read 0x{kind:X2} returned {value.Length} bytes (limit 255).");
        _incoming.Writer.TryWrite(QcyFrameCodec.Frame(kind, value.ToArray()));
    }

    private async Task WriteCharacteristicAsync(byte[] payload, CancellationToken ct)
    {
        var result = await _write.WriteValueAsync(payload.AsBuffer(), _writeOption).AsTask(ct).ConfigureAwait(false);
        if (result != GattCommunicationStatus.Success)
            throw new IOException($"QCY GATT write failed: {result}");
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _incoming.Writer.TryComplete();
        _state.ValueChanged -= OnValueChanged;
        _battery.ValueChanged -= OnValueChanged;
        _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        var unsubscribe = Task.WhenAll(
            UnsubscribeAsync(_state),
            UnsubscribeAsync(_battery));
        await _lifecycle.DisposeAsync(TimeSpan.FromSeconds(2), unsubscribe).ConfigureAwait(false);
    }

    private void ReleaseResources()
    {
        try { _service.Dispose(); }
        finally { _device.Dispose(); }
    }

    private static async Task UnsubscribeAsync(GattCharacteristic characteristic)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None)
                .AsTask(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A disconnected or already released device may refuse the CCCD write.
        }
    }
}
