// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Protocol.Brands.Qcy;

/// <summary>
/// QCY Crossky C50S controller over the companion BLE GATT channel. All reads are explicit
/// micro-frames and the earbuds push no notification on a write, so every setting is confirmed by
/// an independent <c>0x1002</c> state read. Every capability opens only after a valid read-back.
/// </summary>
internal sealed class QcyDeviceController : RequestReplyController
{
    internal const string PromptVolumeOptionId = "qcy-prompt-volume";
    internal const int PromptVolumeLow = 6, PromptVolumeMedium = 10, PromptVolumeHigh = 12;

    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);

    private static readonly IReadOnlyList<DeviceOptionChoice> PromptVolumeChoices =
    [
        new(PromptVolumeLow, "Qcy_PromptVolume_Low"),
        new(PromptVolumeMedium, "Qcy_PromptVolume_Medium"),
        new(PromptVolumeHigh, "Qcy_PromptVolume_High"),
    ];

    private readonly QcyFrameCodec _codec = new();
    private QcyCrosskyC50sProfile _profile;
    private int _awaitingKind;

    internal QcyDeviceController(IDuplexByteChannel channel, ControllerContext context, QcyCrosskyC50sProfile profile)
        : base(channel, context)
    {
        _profile = profile;
    }

    protected override bool CanRunCommands => base.CanRunCommands && Store.Current.Device?.DeviceId == DeviceId;

    protected override IReadOnlyList<BrandPacket> Decode(ReadOnlySpan<byte> bytes) =>
        [.. _codec.Feed(bytes).Select(f => new BrandPacket(f.Kind, 0, f.Payload))];

    protected override void HandlePacket(BrandPacket packet)
    {
        // Explicit state reads (0x03) are consumed by RequestReplyController; only unsolicited
        // notifications update the store here. A battery push during the battery query is dropped
        // because that query applies its own response as QueryResponse.
        if (packet.Command == QcyFrameCodec.BatteryKind && packet.Command == Volatile.Read(ref _awaitingKind)) return;
        switch (packet.Command)
        {
            case QcyFrameCodec.BatteryKind when QcyFrameCodec.ParseBattery(packet.Payload) is { } levels:
                ApplyBattery(levels, StateSource.DeviceNotification);
                break;
            case QcyFrameCodec.StateNotifyKind when QcyFrameCodec.ParseState(packet.Payload) is { } fields:
                ApplyState(ParseKnownState(fields), StateSource.DeviceNotification, skipPending: true);
                break;
        }
    }

    private async Task<BrandPacket?> QueryAsync(byte[] request, byte kind, CancellationToken ct)
    {
        Volatile.Write(ref _awaitingKind, kind);
        try
        {
            return await ExchangeAsync(request, p => p.Command == kind, ct, RequestTimeout).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _awaitingKind, 0);
        }
    }

    private readonly record struct QcyStateValues(bool? GamingOn, SpatialAudioMode? SpatialMode, int? PromptVolume)
    {
        public bool HasAny => GamingOn is not null || SpatialMode is not null || PromptVolume is not null;
    }

    private static QcyStateValues ParseKnownState(Dictionary<byte, byte[]> fields) => new(
        fields.TryGetValue(QcyFrameCodec.GamingModeTag, out var gaming) ? QcyFrameCodec.ParseGamingMode(gaming) : null,
        fields.TryGetValue(QcyFrameCodec.SpatialAudioTag, out var spatial) ? QcyFrameCodec.ParseSpatialMode(spatial) : null,
        fields.TryGetValue(QcyFrameCodec.PromptVolumeTag, out var prompt) ? QcyFrameCodec.ParsePromptVolume(prompt) : null);

    internal static DeviceOption PromptVolumeOption(int value) =>
        new(PromptVolumeOptionId, "Qcy_PromptVolume", value, PromptVolumeChoices, 10);

    private static BatteryStatus ApplyBatteryLevels(BatteryStatus current, QcyBatteryLevels levels, DateTimeOffset now, StateSource source)
    {
        var battery = current;
        battery = SetLevel(battery, BatteryComponent.Left, levels.Left);
        battery = SetLevel(battery, BatteryComponent.Right, levels.Right);
        return SetLevel(battery, BatteryComponent.Case, levels.Case);

        BatteryStatus SetLevel(BatteryStatus battery, BatteryComponent component, int? level) =>
            battery.With(component, level is { } value ? Observed.From(new BatteryReading(value, null), now, source) : null);
    }

    private void ApplyBattery(QcyBatteryLevels levels, StateSource source)
    {
        var now = Now;
        Store.TryUpdate(DeviceId, s => s with
        {
            Battery = ApplyBatteryLevels(s.Battery, levels, now, source),
            LastUpdateSource = source,
        });
    }

    private static DeviceState ApplyStateTo(DeviceState state, QcyStateValues values, StateSource source, DateTimeOffset now, bool skipPending = false)
    {
        var next = state;
        if (values.GamingOn is { } gaming && !(skipPending && state.IsPending(PendingKeys.Toggle(DeviceToggle.GamingMode))))
            next = next with { Toggles = next.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(gaming, now, source)) };
        if (values.SpatialMode is { } spatial && !(skipPending && state.IsPending(PendingKeys.Spatial)))
            next = next with { Spatial = Observed.From(spatial, now, source) };
        if (values.PromptVolume is { } prompt && !(skipPending && state.IsPending(PendingKeys.Option(PromptVolumeOptionId))))
            next = next with { Options = next.Options.SetItem(PromptVolumeOptionId, Observed.From(PromptVolumeOption(prompt), now, source)) };
        return next;
    }

    private void ApplyState(QcyStateValues values, StateSource source, bool skipPending = false)
    {
        // A state report with only unknown or invalid tags changes nothing in the store.
        if (!values.HasAny) return;
        var now = Now;
        Store.TryUpdate(DeviceId, s =>
        {
            var next = ApplyStateTo(s, values, source, now, skipPending);
            return ReferenceEquals(next, s) ? s : next with { LastUpdateSource = source };
        });
    }

    protected override async Task<bool> StartSessionAsync(CancellationToken cancellationToken)
    {
        await Operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var firmwareReply = await QueryAsync(QcyFrameCodec.EncodeReadFirmware(), QcyFrameCodec.FirmwareKind, cancellationToken).ConfigureAwait(false);
            string? firmware = firmwareReply is null ? null : QcyFrameCodec.ParseFirmware(firmwareReply.Payload);

            var batteryReply = await QueryAsync(QcyFrameCodec.EncodeReadBattery(), QcyFrameCodec.BatteryKind, cancellationToken).ConfigureAwait(false);
            var battery = batteryReply is null ? null : QcyFrameCodec.ParseBattery(batteryReply.Payload);
            if (battery is null) return false;

            var stateReply = await QueryAsync(QcyFrameCodec.EncodeReadState(), QcyFrameCodec.StateKind, cancellationToken).ConfigureAwait(false);
            var stateFields = stateReply is null ? null : QcyFrameCodec.ParseState(stateReply.Payload);
            if (stateFields is null) return false;
            var state = ParseKnownState(stateFields);

            _profile = _profile.With(
                battery: true,
                firmware: firmware is not null,
                gaming: state.GamingOn is not null,
                spatial: state.SpatialMode is not null,
                promptVolume: state.PromptVolume is not null);

            var now = Now;
            Store.TryUpdate(DeviceId, s =>
            {
                var next = s with
                {
                    Profile = _profile,
                    Connection = s.Connection == DeviceConnectionState.ControlConnecting ? DeviceConnectionState.ControlReady : s.Connection,
                    Battery = ApplyBatteryLevels(s.Battery, battery, now, StateSource.QueryResponse),
                    LastUpdateSource = StateSource.QueryResponse,
                };
                if (firmware is not null)
                    next = next with { Firmware = Observed.From(new FirmwareInfo(firmware, null, new Dictionary<string, string>()), now, StateSource.QueryResponse) };
                if (state.HasAny) next = ApplyStateTo(next, state, StateSource.QueryResponse, now);
                return next;
            });
            StartPolling();
            return true;
        }
        finally
        {
            Operations.Release();
        }
    }

    public override Task<CommandResult> RefreshAsync(CancellationToken cancellationToken) => RunExclusiveAsync(Operations, async ct =>
    {
        var batteryReply = await QueryAsync(QcyFrameCodec.EncodeReadBattery(), QcyFrameCodec.BatteryKind, ct).ConfigureAwait(false);
        var battery = batteryReply is null ? null : QcyFrameCodec.ParseBattery(batteryReply.Payload);
        var stateReply = await QueryAsync(QcyFrameCodec.EncodeReadState(), QcyFrameCodec.StateKind, ct).ConfigureAwait(false);
        var stateFields = stateReply is null ? null : QcyFrameCodec.ParseState(stateReply.Payload);

        if (batteryReply is null || battery is null)
            return batteryReply is null
                ? TimedOut
                : new CommandResult(CommandStatus.Rejected, "The earbuds returned a malformed battery report.");
        if (stateReply is null || stateFields is null)
            return stateReply is null
                ? TimedOut
                : new CommandResult(CommandStatus.Rejected, "The earbuds returned a malformed state report.");
        var state = ParseKnownState(stateFields);

        string? firmware = null;
        if (!_profile.FirmwareConfirmed)
        {
            var firmwareReply = await QueryAsync(QcyFrameCodec.EncodeReadFirmware(), QcyFrameCodec.FirmwareKind, ct).ConfigureAwait(false);
            if (firmwareReply is not null) firmware = QcyFrameCodec.ParseFirmware(firmwareReply.Payload);
        }
        if (Closed.IsCompleted || Store.Current.Device?.DeviceId != DeviceId) return CommandResult.NotConnected;

        _profile = _profile.With(
            battery: true,
            firmware: firmware is not null,
            gaming: state.GamingOn is not null,
            spatial: state.SpatialMode is not null,
            promptVolume: state.PromptVolume is not null);
        var now = Now;
        Store.TryUpdate(DeviceId, s =>
        {
            var next = s with
            {
                Profile = _profile,
                Battery = ApplyBatteryLevels(s.Battery, battery, now, StateSource.QueryResponse),
                LastUpdateSource = StateSource.QueryResponse,
            };
            if (firmware is not null)
                next = next with { Firmware = Observed.From(new FirmwareInfo(firmware, null, new Dictionary<string, string>()), now, StateSource.QueryResponse) };
            if (state.HasAny) next = ApplyStateTo(next, state, StateSource.QueryResponse, now);
            return next;
        });
        return CommandResult.Ok;
    }, cancellationToken);

    private async Task<CommandResult> ConfirmWriteAsync(
        byte tag,
        byte[] value,
        Func<byte[], bool> matches,
        Action onConfirmed,
        CancellationToken ct)
    {
        if (Closed.IsCompleted) return CommandResult.NotConnected;
        if (!await WriteAsync(QcyFrameCodec.EncodeWriteCommand(tag, value), ct).ConfigureAwait(false))
            return new CommandResult(CommandStatus.TransportError, "The QCY control channel write failed.");
        // On real Crossky C50S firmware, 0x1002 can briefly return the previous value right after a write
        // completes (observed on prompt volume 0x1D). Re-read independently up to a short bound before rejecting.
        const int maxReadAttempts = 5;
        for (int attempt = 0; attempt < maxReadAttempts; attempt++)
        {
            if (attempt > 0) await Task.Delay(TimeSpan.FromMilliseconds(150), Context.Time, ct).ConfigureAwait(false);
            var reply = await QueryAsync(QcyFrameCodec.EncodeReadState(), QcyFrameCodec.StateKind, ct).ConfigureAwait(false);
            if (Closed.IsCompleted || Store.Current.Device?.DeviceId != DeviceId) return CommandResult.NotConnected;
            if (reply is null) return TimedOut;
            var fields = QcyFrameCodec.ParseState(reply.Payload);
            if (fields is null)
                return new CommandResult(CommandStatus.Rejected, "The earbuds returned a malformed state report.");
            if (fields.TryGetValue(tag, out var actual) && matches(actual))
            {
                onConfirmed();
                return CommandResult.Ok;
            }
        }
        return new CommandResult(CommandStatus.Rejected, "The earbuds did not confirm the requested setting.");
    }

    public override Task<CommandResult> SetToggleAsync(DeviceToggle toggle, bool enabled, CancellationToken cancellationToken)
    {
        if (toggle != DeviceToggle.GamingMode || !_profile.GamingConfirmed)
            return Task.FromResult(NotSupported(toggle.ToString()));
        byte value = enabled ? (byte)0x01 : (byte)0x02;
        return RunCommandAsync(PendingKeys.Toggle(toggle), Operations, ct => ConfirmWriteAsync(
                QcyFrameCodec.GamingModeTag, [value],
                actual => QcyFrameCodec.ParseGamingMode(actual) == enabled,
                () => Store.TryUpdate(DeviceId, s => s with
                {
                    Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(enabled, Now, StateSource.CommandConfirmation)),
                    LastUpdateSource = StateSource.CommandConfirmation,
                }),
                ct),
            cancellationToken,
            s => s with { Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(enabled, Now, StateSource.Optimistic)) });
    }

    public override Task<CommandResult> SetSpatialAudioAsync(SpatialAudioMode mode, CancellationToken cancellationToken = default)
    {
        if (mode is not (SpatialAudioMode.Off or SpatialAudioMode.Fixed))
            return Task.FromResult(NotSupported("Spatial mode"));
        if (!_profile.SpatialConfirmed)
            return Task.FromResult(NotSupported("Spatial audio"));
        byte value = mode == SpatialAudioMode.Off ? (byte)0x00 : (byte)0x01;
        return RunCommandAsync(PendingKeys.Spatial, Operations, ct => ConfirmWriteAsync(
                QcyFrameCodec.SpatialAudioTag, [value],
                actual => QcyFrameCodec.ParseSpatialMode(actual) == mode,
                () => Store.TryUpdate(DeviceId, s => s with
                {
                    Spatial = Observed.From(mode, Now, StateSource.CommandConfirmation),
                    LastUpdateSource = StateSource.CommandConfirmation,
                }),
                ct),
            cancellationToken,
            s => s with { Spatial = Observed.From(mode, Now, StateSource.Optimistic) });
    }

    public override Task<CommandResult> SetOptionAsync(string id, int value, CancellationToken cancellationToken = default)
    {
        if (id != PromptVolumeOptionId) return Task.FromResult(NotSupported($"Option {id}"));
        if (value is not (PromptVolumeLow or PromptVolumeMedium or PromptVolumeHigh))
            return Task.FromResult(NotSupported($"Prompt volume {value}"));
        if (!_profile.PromptVolumeConfirmed)
            return Task.FromResult(NotSupported("Prompt volume"));
        byte[] payload = [(byte)value, QcyFrameCodec.PromptVolumeScale];
        return RunCommandAsync(PendingKeys.Option(PromptVolumeOptionId), Operations, ct => ConfirmWriteAsync(
                QcyFrameCodec.PromptVolumeTag, payload,
                actual => QcyFrameCodec.ParsePromptVolume(actual) == value,
                () => Store.TryUpdate(DeviceId, s => s with
                {
                    Options = s.Options.SetItem(PromptVolumeOptionId, Observed.From(PromptVolumeOption(value), Now, StateSource.CommandConfirmation)),
                    LastUpdateSource = StateSource.CommandConfirmation,
                }),
                ct),
            cancellationToken,
            s => s with { Options = s.Options.SetItem(PromptVolumeOptionId, Observed.From(PromptVolumeOption(value), Now, StateSource.Optimistic)) });
    }
}
