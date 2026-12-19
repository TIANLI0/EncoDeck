// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Oppo.Models;
using EncoDeck.Protocol.Transport;
using EncoDeck.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Tests.Protocol;

public sealed class OppoLeAudioNoiseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly NoiseControlState Anc = new(NoiseControlMode.NoiseCancellation);
    private static readonly NoiseControlState Off = new(NoiseControlMode.Off);
    private readonly DeviceIdentity _device = new("x4", "OPPO Enco X4", new BluetoothAddress(0x112233445566));
    private readonly DeviceStateStore _store = new();
    private readonly FakeOppoDevice _main = new();
    private readonly FakeOppoDevice _primary = new();
    private int _opens;

    private OppoDeviceController Create(bool le = true, bool bridge = false, OppoModelDefinition? model = null,
        Func<CancellationToken, Task<ChannelOpenResult>>? open = null)
    {
        var profile = new OppoDeviceProfile(model ?? OppoModels.EncoX4);
        _store.Reset(DeviceState.Empty with
        {
            Device = _device, Profile = profile, Connection = DeviceConnectionState.ControlReady,
            IsLeAudio = le, IsLeAudioBonded = true, LeAudioLinks = new(true, true, true, true), LinkViaBridge = bridge,
        });
        return (OppoDeviceController)profile.CreateController(_main.Channel, new ControllerContext(
            _device, _store, () => true, NullLoggerFactory.Instance, TimeProvider.System)
        {
            OpenPrimaryGatt = ct =>
            {
                _opens++;
                return open?.Invoke(ct) ?? Open(_primary);
            },
        });
    }

    private static Task<ChannelOpenResult> Open(FakeOppoDevice device)
    {
        device.Channel.IsLeAudioTransport = true;
        return Task.FromResult(new ChannelOpenResult(ChannelOpenStatus.Opened, device.Channel, null, null));
    }

    private static IEnumerable<OppoFrame> Sets(FakeOppoDevice device) =>
        device.Channel.WrittenFrames.Where(f => f.Command == OppoCommand.SetNoiseControl);

    [Fact]
    public async Task X4_LiveSwitchToLc3_UsesOnePrimaryPerCommand_AndKeepsRfcomm()
    {
        var restore = new FakeOppoDevice { NoiseIndex = 7 };
        await using var controller = Create(le: false, open: _ => Open(_opens == 1 ? _primary : restore));
        Assert.True(await controller.InitializeAsync(Ct));
        _store.TryUpdate(_device.DeviceId, s => s with { IsLeAudio = true });

        // Firmware 136 pushes the selected mode and current smart level BEFORE acknowledging the SET.
        var respond = _primary.Channel.Responder!;
        _primary.Channel.Responder = request =>
        {
            if (request.Command != OppoCommand.SetNoiseControl) return respond(request);
            _primary.NoiseIndex = 7;
            return [new(0x0204, 0x49, [3, 1, 1, 0x80, 0]), new(0x0204, 0x4A, [3, 4, 1, 0x20, 0]), new(0x8404, 0xF0, [0])];
        };
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Equal("AA0A00000404F00300010102", Convert.ToHexString(Assert.Single(Sets(_primary)).Encode()));
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "smart"), _store.Current.NoiseControl!.Value);
        Assert.Equal(StateSource.CommandConfirmation, _store.Current.NoiseControl.Source);
        Assert.Equal("medium", _store.Current.SmartLevelId);
        Assert.True(_primary.Channel.IsDisposed);

        Assert.True((await controller.SetNoiseControlAsync(Off, Ct)).IsSuccess);
        Assert.Equal("AA0A00000404F00300010101", Convert.ToHexString(Assert.Single(Sets(restore)).Encode()));
        Assert.Equal(Off, _store.Current.NoiseControl!.Value);
        Assert.Equal(StateSource.CommandConfirmation, _store.Current.NoiseControl.Source);
        Assert.Empty(_store.Current.PendingCommands);
        Assert.True(_store.Current.IsLeAudio);
        Assert.Equal(2, _opens);
        Assert.Empty(Sets(_main));
        Assert.False(_main.Channel.IsDisposed);
        foreach (var ear in new[] { _primary, restore })
        {
            Assert.True(ear.Channel.IsDisposed);
            Assert.Equal(new ushort[] { 0x0100, 0x0103, 0x0404, 0x010C }, ear.Channel.WrittenFrames.Select(f => f.Command));
            Assert.Equal(new byte[] { 1, 1 }, ear.Channel.WrittenFrames[^1].Payload);
        }
    }

    [Theory]
    [InlineData(NoiseControlMode.Transparency, null, "010104")]
    [InlineData(NoiseControlMode.NoiseCancellation, "deep", "010110")]
    [InlineData(NoiseControlMode.Adaptive, "standard", "01010020")]
    public async Task X4_UsesExistingModeAndLevelMasksOnGatt(NoiseControlMode mode, string? level, string payload)
    {
        await using var controller = Create();
        var target = new NoiseControlState(mode, level);
        Assert.True((await controller.SetNoiseControlAsync(target, Ct)).IsSuccess);
        Assert.Equal(payload, Convert.ToHexString(Assert.Single(Sets(_primary)).Payload));
        Assert.Equal(target, _store.Current.NoiseControl!.Value);
        Assert.Equal(StateSource.CommandConfirmation, _store.Current.NoiseControl.Source);
        Assert.Empty(Sets(_main));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public async Task Classic_Bridge_OrExistingGatt_ReusesMainChannel(bool le, bool bridge, bool gatt)
    {
        _main.Channel.IsLeAudioTransport = gatt;
        await using var controller = Create(le, bridge);
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Equal(0, _opens);
        Assert.Single(Sets(_main));
    }

    [Fact]
    public async Task X3_UsesMainChannel()
    {
        await using var controller = Create(model: OppoModels.FindByProductId(0x067410));
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Equal(0, _opens);
        Assert.Single(Sets(_main));
    }

    [Fact]
    public async Task X4_LongPressCycle_UsesMainChannel()
    {
        await using var controller = Create();
        Assert.True((await controller.SetNoiseCycleAsync(EarSide.Left, 0x06, Ct)).IsSuccess);
        Assert.Equal(2, Assert.Single(Sets(_main)).Payload[0]);
        Assert.Equal(0, _opens);
    }

    [Theory]
    [InlineData(true, CommandStatus.Unsupported)]
    [InlineData(false, CommandStatus.Rejected)]
    public async Task CapabilityOrWearCheckFails_DoesNotOpenGatt(bool missingCapability, CommandStatus expected)
    {
        if (missingCapability) _main.Capabilities[1] &= 0xFE;
        else _main.Wear = [4, 4, 4];
        await using var controller = Create();
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal(expected, (await controller.SetNoiseControlAsync(Anc, Ct)).Status);
        Assert.Equal(0, _opens);
        Assert.Empty(Sets(_main));
    }

    [Fact]
    public async Task LostAcknowledgement_ReadsBackWithoutRepeatingSet()
    {
        await using var controller = Create();
        _primary.DropSets = true;
        _primary.NoiseIndex = 7;
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Single(Sets(_primary));
        Assert.Empty(_main.Channel.Written);
        Assert.Equal(StateSource.CommandConfirmation, _store.Current.NoiseControl!.Source);
        Assert.True(_primary.Channel.IsDisposed);
    }

    [Fact]
    public async Task SimultaneousCommands_ReleaseFirstSubscriptionBeforeOpeningSecond()
    {
        var second = new FakeOppoDevice();
        bool firstDisposed = false;
        await using var controller = Create(open: _ =>
        {
            if (_opens == 1) return Open(_primary);
            firstDisposed = _primary.Channel.IsDisposed;
            return Open(second);
        });
        var results = await Task.WhenAll(controller.SetNoiseControlAsync(Anc, Ct), controller.SetNoiseControlAsync(Off, Ct));
        Assert.All(results, r => Assert.True(r.IsSuccess));
        Assert.True(firstDisposed);
        Assert.True(second.Channel.IsDisposed);
        Assert.Equal(Off, _store.Current.NoiseControl!.Value);
        Assert.Empty(_store.Current.PendingCommands);
    }

    [Fact]
    public async Task Refused_RefreshesActualMode_DoesNotRetryOrDisableFutureCommands()
    {
        _primary.SetStatus = 1;
        _primary.NoiseIndex = 8;
        var next = new FakeOppoDevice();
        await using var controller = Create(open: _ => Open(_opens == 1 ? _primary : next));
        var result = await controller.SetNoiseControlAsync(Anc, Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(OppoDeviceController.LeAudioNoiseRejectedDetail, result.Detail);
        Assert.Equal(NoiseControlMode.Transparency, _store.Current.NoiseControl!.Value.Mode);
        Assert.Equal(StateSource.CommandConfirmation, _store.Current.NoiseControl.Source);
        Assert.Single(Sets(_primary));
        Assert.Empty(Sets(_main));
        Assert.Empty(_store.Current.PendingCommands);
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Single(Sets(next));
    }

    [Fact]
    public async Task GattClosesAfterSet_OnlyQueriesTheMainChannel()
    {
        await using var controller = Create();
        var respond = _primary.Channel.Responder!;
        _primary.Channel.Responder = request =>
        {
            if (request.Command != OppoCommand.SetNoiseControl) return respond(request);
            _main.NoiseIndex = 7;
            _primary.Channel.RemoteClose();
            return null;
        };
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Single(Sets(_primary));
        Assert.Equal(OppoCommand.QueryNoiseControl, Assert.Single(_main.Channel.WrittenFrames).Command);
        Assert.Equal("smart", _store.Current.NoiseControl!.Value.LevelId);
        Assert.Empty(_store.Current.PendingCommands);
    }

    [Fact]
    public async Task UnavailablePrimary_FallsBackBeforeFirstSet()
    {
        await using var controller = Create(open: _ => Task.FromResult(ChannelOpenResult.Failed(ChannelOpenStatus.DeviceUnreachable, "offline")));
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.True((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Equal(1, _opens);
        Assert.Single(Sets(_main));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PrimaryDisagreesOnIdentityOrCapability_NoWriteOnEitherChannel(bool wrongModel)
    {
        await using var controller = Create();
        Assert.True(await controller.InitializeAsync(Ct));
        if (wrongModel) _primary.ProductId = 0x067410;
        else _primary.Capabilities[1] &= 0xFE;
        Assert.False((await controller.SetNoiseControlAsync(Anc, Ct)).IsSuccess);
        Assert.Empty(Sets(_main));
        Assert.Empty(Sets(_primary));
        Assert.True(_primary.Channel.IsDisposed);
        Assert.Empty(_store.Current.PendingCommands);
        Assert.Equal(Off, _store.Current.NoiseControl!.Value);
    }

    [Fact]
    public async Task HandoverCancelsOpening_DoesNotUseRfcomm()
    {
        await using var controller = Create(open: _ => throw new OperationCanceledException("Pairing is changing."));
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal(CommandStatus.Cancelled, (await controller.SetNoiseControlAsync(Anc, Ct)).Status);
        Assert.Empty(Sets(_main));
        Assert.Empty(_store.Current.PendingCommands);
    }

    [Fact]
    public async Task MainSessionEnds_CancelsPendingGattHandshake()
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var controller = Create();
        _primary.Channel.Responder = _ => { opening.TrySetResult(); return null; };
        var command = controller.SetNoiseControlAsync(Anc, Ct);
        await opening.Task.WaitAsync(TimeSpan.FromSeconds(3), Ct);
        _main.Channel.RemoteClose();
        Assert.False((await command.WaitAsync(TimeSpan.FromSeconds(2), Ct)).IsSuccess);
        Assert.True(_primary.Channel.IsDisposed);
        Assert.Empty(Sets(_primary));
        Assert.Empty(_store.Current.PendingCommands);
    }

    [Fact]
    public async Task CancelWhileOpening_DoesNotFallBackOrLeavePending()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var controller = Create(open: _ =>
        {
            stop.Cancel();
            return Open(_primary);
        });
        Assert.Equal(CommandStatus.Cancelled, (await controller.SetNoiseControlAsync(Anc, stop.Token)).Status);
        Assert.True(_primary.Channel.IsDisposed);
        Assert.Empty(_main.Channel.Written);
        Assert.Empty(Sets(_primary));
        Assert.Empty(_store.Current.PendingCommands);
        Assert.Null(_store.Current.NoiseControl);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeviceOrTransportChangedDuringHandshake_SendsNoSet(bool differentDevice)
    {
        await using var controller = Create(open: _ =>
        {
            if (differentDevice) _store.Reset(DeviceState.Empty with { Device = _device with { DeviceId = "new" }, IsLeAudio = true });
            else _store.TryUpdate(_device.DeviceId, s => s with { IsLeAudio = false });
            return Open(_primary);
        });
        Assert.Equal(CommandStatus.Cancelled, (await controller.SetNoiseControlAsync(Anc, Ct)).Status);
        Assert.True(_primary.Channel.IsDisposed);
        Assert.Empty(Sets(_primary));
        Assert.Empty(Sets(_main));
        Assert.Empty(_store.Current.PendingCommands);
        Assert.Null(_store.Current.NoiseControl);
    }
}
