// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Protocol.Brands.Rose;

/// <summary>
/// ROSE Ceramics MK2 controller: batch <c>0xFA</c> queries and single-command writes over the
/// <c>FF … AA</c> / <c>DD … AA</c> framing. Writes are never trusted from the <c>0xFE</c> ACK alone;
/// every change is confirmed by an independent read-back query.
/// </summary>
internal sealed class RoseDeviceController(IDuplexByteChannel channel, ControllerContext context, RoseCeramicsMk2Profile profile)
    : RequestReplyController(channel, context)
{
    internal const byte QueryCommand = 0xFA;
    internal const byte FirmwareCommand = 0x0D;
    internal const byte BatteryCommand = 0x0C;
    internal const byte NoiseModeCommand = 0x09;
    internal const byte AncLevelCommand = 0x2C;
    internal const byte EqualizerCommand = 0x2A;
    internal const byte GamingCommand = 0x0E;
    internal const byte AckCommand = 0xFE;

    /// <summary>Internal command id for one decoded RX frame carrying all of its LTV items in the payload.</summary>
    private const ushort FramePacket = 0x100;

    private static readonly byte[] QueryIds = [FirmwareCommand, BatteryCommand, NoiseModeCommand, AncLevelCommand, EqualizerCommand, GamingCommand];

    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ReadbackAttemptTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ConfirmWindow = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReadbackRetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly RoseFrameCodec _codec = new();
    private RoseCeramicsMk2Profile _profile = profile;
    private int _txSeq;
    private byte? _noiseWire;
    private string? _ancLevelId;
    private bool _noiseSeen, _ancLevelSeen, _eqSeen, _gameSeen;
    private int _querying;

    // RX sequence numbers are the earbuds' own counter, not an echo of our TX sequence, so replies
    // are matched by command/value only.
    protected override IReadOnlyList<BrandPacket> Decode(ReadOnlySpan<byte> bytes)
    {
        var frames = _codec.Feed(bytes);
        var packets = new List<BrandPacket>(frames.Count);
        foreach (var frame in frames)
        {
            Context.Trace?.OnBrandFrame(FrameDirection.Received, Describe(frame), Now);
            packets.Add(new BrandPacket(FramePacket, frame.Seq, RoseFrameCodec.SerializeLtvs(frame.Items)));
        }
        return packets;
    }

    private static string Describe(RoseFrame frame) =>
        $"rose rx seq {frame.Seq:X2} {string.Join(' ', frame.Items.Select(i => $"{i.Command:X2}/{i.Data.Length}"))}";

    private static string Hex(ReadOnlySpan<byte> data) =>
        data.IsEmpty ? "-" : string.Join(' ', Convert.ToHexString(data).Chunk(2).Select(c => new string(c)));

    protected override void HandlePacket(BrandPacket packet)
    {
        if (packet.Command != FramePacket) return;
        Touch();
        var source = Volatile.Read(ref _querying) > 0 ? StateSource.QueryResponse : StateSource.DeviceNotification;
        foreach (var item in RoseFrameCodec.ParseLtvs(packet.Payload))
            Apply(item, source);
    }

    private void Apply(RoseLtv item, StateSource source)
    {
        switch (item.Command)
        {
            case FirmwareCommand:
                ApplyFirmware(item.Data, source);
                break;
            case BatteryCommand:
                ApplyBattery(item.Data, source);
                break;
            case NoiseModeCommand:
                ApplyNoiseMode(item.Data, source);
                break;
            case AncLevelCommand:
                ApplyAncLevel(item.Data, source);
                break;
            case EqualizerCommand:
                ApplyEqualizer(item.Data, source);
                break;
            case GamingCommand:
                ApplyGaming(item.Data, source);
                break;
            // 0xFE is only an acknowledgement; it never carries state. Unknown items are ignored.
            case AckCommand:
            default:
                break;
        }
    }

    private void ApplyFirmware(byte[] data, StateSource source)
    {
        if (data.Length != 3) return;
        string version = data[0] <= 9 && data[1] <= 9 && data[2] <= 9
            ? $"{data[0]}{data[1]}{data[2]}"
            : $"{data[0]}.{data[1]}.{data[2]}";
        Store.TryUpdate(DeviceId, s => s with
        {
            Firmware = Observed.From(new FirmwareInfo(version, null, new Dictionary<string, string>()), Now, source),
        });
    }

    private void ApplyBattery(byte[] data, StateSource source)
    {
        if (data.Length != 3) return;
        BatteryComponent[] components = [BatteryComponent.Left, BatteryComponent.Right, BatteryComponent.Case];
        Store.TryUpdate(DeviceId, s =>
        {
            var battery = s.Battery;
            bool changed = false;
            for (int i = 0; i < components.Length; i++)
            {
                if (data[i] == 0 || data[i] > 100) continue;
                battery = battery.With(components[i], Observed.From(new BatteryReading(data[i], null), Now, source));
                changed = true;
            }
            return changed ? s with { Battery = battery, LastUpdateSource = source } : s;
        });
    }

    private void ApplyNoiseMode(byte[] data, StateSource source)
    {
        if (data is not [var mode]) return;
        NoiseControlState state;
        switch (mode)
        {
            case 0x01:
                state = new NoiseControlState(NoiseControlMode.NoiseCancellation, _ancLevelId);
                break;
            case 0x02:
                state = new NoiseControlState(NoiseControlMode.Off);
                break;
            case 0x03:
                state = new NoiseControlState(NoiseControlMode.Transparency);
                break;
            case 0x04:
                state = new NoiseControlState(NoiseControlMode.NoiseCancellation, "anti-wind");
                break;
            default:
                return;
        }
        _noiseWire = mode;
        Confirm(noise: true);
        Store.TryUpdate(DeviceId, s => s with { NoiseControl = Observed.From(state, Now, source) });
    }

    private void ApplyAncLevel(byte[] data, StateSource source)
    {
        if (data is not [var level]) return;
        string? id = level switch { 0x01 => "light", 0x03 => "medium", 0x05 => "deep", _ => null };
        if (id is null) return;
        _ancLevelId = id;
        Confirm(ancLevel: true);
        if (_noiseWire == 0x01)
            Store.TryUpdate(DeviceId, s => s with
            {
                NoiseControl = Observed.From(new NoiseControlState(NoiseControlMode.NoiseCancellation, id), Now, source),
            });
    }

    private void ApplyEqualizer(byte[] data, StateSource source)
    {
        if (data is not [var raw] || raw > 2) return;
        Confirm(eq: true);
        string id = raw.ToString();
        Store.TryUpdate(DeviceId, s => s with
        {
            Equalizer = Observed.From(new EqualizerState(id, raw), Now, source),
        });
    }

    private void ApplyGaming(byte[] data, StateSource source)
    {
        if (data is not [var value] || value > 1) return;
        Confirm(game: true);
        Store.TryUpdate(DeviceId, s => s with
        {
            Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(value == 1, Now, source)),
        });
    }

    private void Confirm(bool noise = false, bool ancLevel = false, bool eq = false, bool game = false)
    {
        bool changed = (noise && !_noiseSeen) || (ancLevel && !_ancLevelSeen) || (eq && !_eqSeen) || (game && !_gameSeen);
        _noiseSeen |= noise;
        _ancLevelSeen |= ancLevel;
        _eqSeen |= eq;
        _gameSeen |= game;
        if (!changed) return;
        _profile = _profile.With(noise: _noiseSeen, ancLevel: _ancLevelSeen, eq: _eqSeen, game: _gameSeen);
        Store.TryUpdate(DeviceId, s => s with { Profile = _profile });
    }

    private void ResetSession()
    {
        _profile = new RoseCeramicsMk2Profile();
        _noiseWire = null;
        _ancLevelId = null;
        _noiseSeen = _ancLevelSeen = _eqSeen = _gameSeen = false;
    }

    private byte NextSeq()
    {
        int seq = Interlocked.Increment(ref _txSeq) - 1;
        return (byte)seq;
    }

    private async Task<BrandPacket?> ExchangePayload(byte[] payload, Func<BrandPacket, bool> match, CancellationToken ct, TimeSpan? timeout = null)
    {
        byte[] frame = RoseFrameCodec.Encode(NextSeq(), payload);
        Context.Trace?.OnBrandFrame(FrameDirection.Sent, $"rose tx {Hex(frame)}", Now);
        bool query = payload.Length > 0 && payload[0] == QueryCommand;
        if (query) Interlocked.Increment(ref _querying);
        try
        {
            return await ExchangeAsync(frame, p => p.Command == FramePacket && match(p), ct, timeout).ConfigureAwait(false);
        }
        finally
        {
            if (query) Interlocked.Decrement(ref _querying);
        }
    }

    private static byte[] QueryPayload(params byte[] ids) => [QueryCommand, .. ids];

    private static bool HasItem(BrandPacket packet, byte command, params byte[] expected)
    {
        if (packet.Command != FramePacket) return false;
        foreach (var item in RoseFrameCodec.ParseLtvs(packet.Payload))
            if (item.Command == command && item.Data.AsSpan().SequenceEqual(expected)) return true;
        return false;
    }

    private static bool HasAnyItem(BrandPacket packet, byte[] commands, int length)
    {
        if (packet.Command != FramePacket) return false;
        foreach (var item in RoseFrameCodec.ParseLtvs(packet.Payload))
            if (item.Data.Length == length && commands.Contains(item.Command)) return true;
        return false;
    }

    private static bool HasValidStartup(BrandPacket packet)
    {
        if (packet.Command != FramePacket) return false;
        foreach (var item in RoseFrameCodec.ParseLtvs(packet.Payload))
        {
            if (item.Command == FirmwareCommand && item.Data.Length == 3) return true;
            if (item.Command == BatteryCommand && item.Data.Length == 3 && item.Data.Any(v => v != 0 && v <= 100)) return true;
        }
        return false;
    }

    protected override async Task<bool> StartSessionAsync(CancellationToken cancellationToken)
    {
        await Operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ResetSession();
            Store.TryUpdate(DeviceId, s => s with
            {
                Profile = _profile,
                Battery = BatteryStatus.Unknown,
                NoiseControl = null,
                Equalizer = null,
                Toggles = s.Toggles.Clear(),
                Firmware = null,
            });
            var response = await ExchangePayload(QueryPayload(QueryIds), HasValidStartup, cancellationToken, StartupTimeout).ConfigureAwait(false);
            if (response is null)
            {
                EndSession();
                return false;
            }
            StartPolling();
            return true;
        }
        finally
        {
            Operations.Release();
        }
    }

    protected override bool CanRunCommands => base.CanRunCommands && Store.Current.Device?.DeviceId == DeviceId;

    public override Task<CommandResult> RefreshAsync(CancellationToken cancellationToken) => RunExclusiveAsync(Operations, async ct =>
    {
        var response = await ExchangePayload(QueryPayload(QueryIds), HasValidStartup, ct, StartupTimeout).ConfigureAwait(false);
        if (response is null)
        {
            EndSession();
            return TimedOut;
        }
        return CommandResult.Ok;
    }, cancellationToken);

    /// <summary>
    /// Sends one write and waits briefly for its optional ACK, then confirms the new value by independent
    /// read-back for up to <see cref="ConfirmWindow"/> (a voice prompt delays some settings). The ACK can
    /// never succeed on its own.
    /// </summary>
    private async Task<CommandResult> WriteConfirmed(byte command, byte value, byte[] readIds, Func<BrandPacket, bool> confirmed, CancellationToken ct)
    {
        long started = Context.Time.GetTimestamp();
        await ExchangePayload([command, value], frame => HasItem(frame, AckCommand), ct, AckTimeout).ConfigureAwait(false);
        if (Closed.IsCompleted || Store.Current.Device?.DeviceId != DeviceId) return TimedOut;
        bool answered = false;
        while (true)
        {
            var response = await ExchangePayload(QueryPayload(readIds),
                frame => HasAnyItem(frame, readIds, 1), ct, ReadbackAttemptTimeout).ConfigureAwait(false);
            if (Closed.IsCompleted || Store.Current.Device?.DeviceId != DeviceId) return TimedOut;
            if (response is not null)
            {
                answered = true;
                if (confirmed(response)) return CommandResult.Ok;
            }
            if (Context.Time.GetElapsedTime(started) >= ConfirmWindow) break;
            await Task.Delay(ReadbackRetryDelay, Context.Time, ct).ConfigureAwait(false);
        }
        if (!answered)
        {
            EndSession();
            return TimedOut;
        }
        return new CommandResult(CommandStatus.Rejected, "The earbuds did not report the requested value.");
    }

    public override Task<CommandResult> SetNoiseControlAsync(NoiseControlState target, CancellationToken cancellationToken)
    {
        if (!_profile.NoiseConfirmed) return Task.FromResult(NotSupported("Noise control"));
        NoiseControlState requested;
        if (target is { Mode: NoiseControlMode.NoiseCancellation, LevelId: null })
        {
            // Top-level ANC toggles omit the level: keep the level this connection already confirmed.
            requested = _profile.AncLevelConfirmed && _ancLevelId is not null
                ? new NoiseControlState(NoiseControlMode.NoiseCancellation, _ancLevelId)
                : new NoiseControlState(NoiseControlMode.NoiseCancellation);
        }
        else
        {
            var option = _profile.NoiseControlOptions.FirstOrDefault(o => o.Matches(target));
            if (option is null) return Task.FromResult(NotSupported("Noise control"));
            requested = option.ToState();
        }
        return RunCommandAsync(PendingKeys.NoiseControl, Operations, async ct =>
        {
            var result = await WriteNoiseAsync(requested, ct).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                var state = requested is { Mode: NoiseControlMode.NoiseCancellation, LevelId: null } && _ancLevelId is not null
                    ? new NoiseControlState(NoiseControlMode.NoiseCancellation, _ancLevelId)
                    : requested;
                Store.TryUpdate(DeviceId, s => s.NoiseControl is { } current && current.Value == state
                    ? s with { NoiseControl = Observed.From(state, Now, StateSource.CommandConfirmation) }
                    : s);
            }
            return result;
        }, cancellationToken, s => s with
        {
            NoiseControl = Observed.From(requested, Now, StateSource.Optimistic),
        });
    }

    private async Task<CommandResult> WriteNoiseAsync(NoiseControlState requested, CancellationToken ct)
    {
        switch (requested.Mode)
        {
            case NoiseControlMode.Off:
                return await WriteConfirmed(NoiseModeCommand, 0x02, [NoiseModeCommand],
                    frame => HasItem(frame, NoiseModeCommand, 0x02), ct).ConfigureAwait(false);
            case NoiseControlMode.Transparency:
                return await WriteConfirmed(NoiseModeCommand, 0x03, [NoiseModeCommand],
                    frame => HasItem(frame, NoiseModeCommand, 0x03), ct).ConfigureAwait(false);
            case NoiseControlMode.NoiseCancellation when requested.LevelId == "anti-wind":
                return await WriteConfirmed(NoiseModeCommand, 0x04, [NoiseModeCommand],
                    frame => HasItem(frame, NoiseModeCommand, 0x04), ct).ConfigureAwait(false);
            case NoiseControlMode.NoiseCancellation when requested.LevelId is null:
                return await WriteConfirmed(NoiseModeCommand, 0x01, [NoiseModeCommand, AncLevelCommand],
                    frame => HasItem(frame, NoiseModeCommand, 0x01), ct).ConfigureAwait(false);
            case NoiseControlMode.NoiseCancellation when AncLevelWire(requested.LevelId) is { } level:
                if (_noiseWire != 0x01)
                {
                    var mode = await WriteConfirmed(NoiseModeCommand, 0x01, [NoiseModeCommand],
                        frame => HasItem(frame, NoiseModeCommand, 0x01), ct).ConfigureAwait(false);
                    if (!mode.IsSuccess) return mode;
                }
                return await WriteConfirmed(AncLevelCommand, level, [NoiseModeCommand, AncLevelCommand],
                    frame => HasItem(frame, NoiseModeCommand, 0x01) && HasItem(frame, AncLevelCommand, level), ct).ConfigureAwait(false);
            default:
                return NotSupported("Noise control");
        }
    }

    private static byte? AncLevelWire(string? levelId) => levelId switch
    {
        "light" => 0x01,
        "medium" => 0x03,
        "deep" => 0x05,
        _ => null,
    };

    public override Task<CommandResult> SetEqualizerPresetAsync(string presetId, CancellationToken cancellationToken)
    {
        if (!_profile.EqConfirmed) return Task.FromResult(NotSupported("Equalizer"));
        if (_profile.EqualizerPresets.All(p => p.Id != presetId) || EqWire(presetId) is not { } wire)
            return Task.FromResult(NotSupported("Equalizer"));
        return RunCommandAsync(PendingKeys.Equalizer, Operations, async ct =>
        {
            var result = await WriteConfirmed(EqualizerCommand, wire, [EqualizerCommand],
                frame => HasItem(frame, EqualizerCommand, wire), ct).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                var state = new EqualizerState(presetId, wire);
                Store.TryUpdate(DeviceId, s => s.Equalizer is { } current
                    && current.Value.ActivePresetId == presetId && current.Value.RawPresetValue == wire
                    ? s with { Equalizer = Observed.From(state, Now, StateSource.CommandConfirmation) }
                    : s);
            }
            return result;
        }, cancellationToken, s => s with
        {
            Equalizer = Observed.From(new EqualizerState(presetId, wire), Now, StateSource.Optimistic),
        });
    }

    private static byte? EqWire(string presetId) => presetId switch { "0" => 0x00, "1" => 0x01, "2" => 0x02, _ => null };

    public override Task<CommandResult> SetToggleAsync(DeviceToggle toggle, bool enabled, CancellationToken cancellationToken)
    {
        if (toggle != DeviceToggle.GamingMode || !_profile.GameConfirmed)
            return Task.FromResult(NotSupported(toggle.ToString()));
        byte value = enabled ? (byte)0x01 : (byte)0x00;
        return RunCommandAsync(PendingKeys.Toggle(toggle), Operations, async ct =>
        {
            var result = await WriteConfirmed(GamingCommand, value, [GamingCommand],
                frame => HasItem(frame, GamingCommand, value), ct).ConfigureAwait(false);
            if (result.IsSuccess)
                Store.TryUpdate(DeviceId, s => s.Toggles.TryGetValue(DeviceToggle.GamingMode, out var current) && current.Value == enabled
                    ? s with { Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(enabled, Now, StateSource.CommandConfirmation)) }
                    : s);
            return result;
        }, cancellationToken, s => s with
        {
            Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(enabled, Now, StateSource.Optimistic)),
        });
    }
}
