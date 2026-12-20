// SPDX-License-Identifier: GPL-3.0-only
// Frame vectors are captures from ROSE Ceramics MK2 firmware 160 via the RoseLink app.
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Brands.Rose;
using EncoDeck.Protocol.Transport;
using EncoDeck.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Tests.Protocol;

public class RoseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DeviceIdentity Identity = new("dev-rose", "ROSE Ceramics MK2", new BluetoothAddress(1));

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", ""));

    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    private static byte[] Rx(byte seq, params (byte Command, byte[] Data)[] items)
    {
        var frame = new List<byte> { 0xDD, seq };
        foreach (var (command, data) in items)
        {
            frame.Add((byte)(1 + data.Length));
            frame.Add(command);
            frame.AddRange(data);
        }
        byte sum = 0;
        foreach (byte b in frame) sum = unchecked((byte)(sum + b));
        frame.Add(sum);
        frame.Add(0xAA);
        return [.. frame];
    }

    private static RoseCeramicsMk2Profile BuiltIn() =>
        BuiltInProfiles.Create().OfType<RoseCeramicsMk2Profile>().Single();

    private static DeviceStateStore NewStore()
    {
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with
        {
            Device = Identity,
            Profile = BuiltIn(),
            Connection = DeviceConnectionState.ControlConnecting,
        });
        return store;
    }

    private static IDeviceController Open(FakeRoseDevice device, DeviceStateStore store)
    {
        var profile = (IControllableProfile)store.Current.Profile!;
        var context = new ControllerContext(Identity, store, () => false, NullLoggerFactory.Instance, new RoseFastTime());
        return profile.CreateController(device, context);
    }

    private static (IDeviceController Controller, DeviceStateStore Store) Create(FakeRoseDevice device)
    {
        var store = NewStore();
        return (Open(device, store), store);
    }

    private static async Task Wait(Func<bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        while (!predicate()) await Task.Delay(10, timeout.Token);
    }

    [Theory]
    [InlineData("ROSE Ceramics MK2", 100)]
    [InlineData("ROSE Ceramics-MK2", 100)]
    [InlineData("rose ceramics mk2", 100)]
    [InlineData("弱水时砂 Ceramics MK2", 100)]
    [InlineData("RoseTechnics Ceramics MK2", 100)]
    [InlineData("Ceramics MK2", 0)]
    [InlineData("Ceramics", 0)]
    [InlineData("ROSE Ceramics", 0)]
    [InlineData("ROSE Ceramics X", 0)]
    [InlineData("ROSE Ceramics U", 0)]
    [InlineData("ROSE Ceramics MK2 Pro", 0)]
    [InlineData("Other Ceramics MK2", 0)]
    [InlineData("HONOR CHOICE Earbuds X5s Pro", 0)]
    public void Profile_MatchesOnlyBrandedCeramicsMk2(string name, int score)
    {
        var profile = BuiltIn();
        Assert.Equal(score, profile.MatchScore(new DeviceIdentity("d", name, new BluetoothAddress(1))));
        var registry = new DeviceProfileRegistry(BuiltInProfiles.Create());
        var matched = registry.Match(new DeviceIdentity("d", name, new BluetoothAddress(1)));
        Assert.Equal(score > 0, ReferenceEquals(matched, profile) || matched?.ModelId == profile.ModelId);
    }

    [Fact]
    public void Profile_DescribesModelAndGatesCapabilities()
    {
        var profile = BuiltIn();
        Assert.Equal("rose", profile.Brand);
        Assert.False(profile.IsGeneric);
        Assert.Equal("rose-ceramics-mk2", profile.ModelId);
        Assert.Equal("ROSE Ceramics MK2", profile.DisplayName);
        Assert.Equal("rose-ceramics-mk2", profile.ImageKey);
        Assert.Equal(DeviceForm.Earbuds, profile.Form);
        Assert.Equal(new Guid("0cf12d31-fac3-4553-bd80-d6832e7b3931"), Assert.Single(profile.ControlServiceUuids));
        Assert.False(profile.ManagesLeAudioLink);

        Assert.Equal(CapabilitySupport.Supported, profile.Capabilities.Get(DeviceCapability.BatteryLevel).Support);
        Assert.Equal(CapabilitySupport.Unsupported, profile.Capabilities.Get(DeviceCapability.ChargingStatus).Support);
        Assert.Equal(CapabilitySupport.Supported, profile.Capabilities.Get(DeviceCapability.FirmwareInformation).Support);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.NoiseCancellationLevel).Support);
        Assert.Equal(CapabilitySupport.Unsupported, profile.Capabilities.Get(DeviceCapability.AdaptiveNoiseCancellation).Support);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.Equalizer).Support);
        Assert.Equal(CapabilitySupport.Unsupported, profile.Capabilities.Get(DeviceCapability.CustomEqualizer).Support);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.GamingMode).Support);
        Assert.Empty(profile.Toggles);
        Assert.Empty(profile.NoiseControlOptions);
        Assert.Empty(profile.EqualizerPresets);

        var modeOnly = new RoseCeramicsMk2Profile(noiseConfirmed: true);
        Assert.Equal(CapabilitySupport.Supported, modeOnly.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
        Assert.Equal(CapabilitySupport.Unknown, modeOnly.Capabilities.Get(DeviceCapability.NoiseCancellationLevel).Support);
        Assert.Equal(
            new (NoiseControlMode, string?, string)[]
            {
                (NoiseControlMode.Off, null, "NoiseMode_Off"),
                (NoiseControlMode.NoiseCancellation, null, "NoiseMode_NoiseCancellation"),
                (NoiseControlMode.NoiseCancellation, "anti-wind", "NoiseLevel_AntiWind"),
                (NoiseControlMode.Transparency, null, "NoiseMode_Transparency"),
            },
            modeOnly.NoiseControlOptions.Select(o => (o.Mode, o.LevelId, o.ResourceKey)));

        var confirmed = new RoseCeramicsMk2Profile(noiseConfirmed: true, ancLevelConfirmed: true, eqConfirmed: true, gameConfirmed: true);
        Assert.Equal(CapabilitySupport.Supported, confirmed.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
        Assert.Equal(CapabilitySupport.Supported, confirmed.Capabilities.Get(DeviceCapability.NoiseCancellationLevel).Support);
        Assert.Equal(CapabilitySupport.Supported, confirmed.Capabilities.Get(DeviceCapability.Equalizer).Support);
        Assert.Equal(CapabilitySupport.Supported, confirmed.Capabilities.Get(DeviceCapability.GamingMode).Support);
        Assert.Equal(new[] { DeviceToggle.GamingMode }, confirmed.Toggles);
        Assert.Equal(
            new (NoiseControlMode, string?, string, string)[]
            {
                (NoiseControlMode.Off, null, "Off", "NoiseMode_Off"),
                (NoiseControlMode.NoiseCancellation, "deep", "Deep", "NoiseLevel_Deep"),
                (NoiseControlMode.NoiseCancellation, "medium", "Moderate", "NoiseLevel_Medium"),
                (NoiseControlMode.NoiseCancellation, "light", "Low", "NoiseLevel_Light"),
                (NoiseControlMode.NoiseCancellation, "anti-wind", "Anti-wind", "NoiseLevel_AntiWind"),
                (NoiseControlMode.Transparency, null, "Transparency", "NoiseMode_Transparency"),
            },
            confirmed.NoiseControlOptions.Select(o => (o.Mode, o.LevelId, o.DisplayName, o.ResourceKey)));
        Assert.Equal(new[] { "0", "1", "2" }, confirmed.EqualizerPresets.Select(p => p.Id));
        Assert.Equal(new[] { "HIFI", "POP", "ROCK" }, confirmed.EqualizerPresets.Select(p => p.DisplayName));
        Assert.Equal(new[] { "Rose_Eq_Hifi", "Rose_Eq_Pop", "Rose_Eq_Rock" }, confirmed.EqualizerPresets.Select(p => p.ResourceKey));
    }

    [Fact]
    public void Codec_EncodesVerifiedTxFrames()
    {
        Assert.Equal("FF0010FA0D0C092C2D2A0E322B2F0107312E36E5AA",
            Hex(RoseFrameCodec.Encode(0x00, [0xFA, 0x0D, 0x0C, 0x09, 0x2C, 0x2D, 0x2A, 0x0E, 0x32, 0x2B, 0x2F, 0x01, 0x07, 0x31, 0x2E, 0x36])));
        Assert.Equal("FF0007FA0D0C092C2A0E86AA",
            Hex(RoseFrameCodec.Encode(0x00, [0xFA, 0x0D, 0x0C, 0x09, 0x2C, 0x2A, 0x0E])));
        Assert.Equal("FF0202090410AA", Hex(RoseFrameCodec.Encode(0x02, [0x09, 0x04])));
        Assert.Equal("FF06022C0336AA", Hex(RoseFrameCodec.Encode(0x06, [0x2C, 0x03])));
        Assert.Equal("FF0B022A0036AA", Hex(RoseFrameCodec.Encode(0x0B, [0x2A, 0x00])));
        Assert.Equal("FF09020E0119AA", Hex(RoseFrameCodec.Encode(0x09, [0x0E, 0x01])));
        Assert.Throws<ArgumentOutOfRangeException>(() => RoseFrameCodec.Encode(0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => RoseFrameCodec.Encode(0, new byte[251]));
    }

    [Fact]
    public void Codec_DecodesSingleLtvFrames()
    {
        var ack = Assert.Single(new RoseFrameCodec().Feed(Bytes("DD 0F 01 FE EB AA")));
        Assert.Equal(0x0F, ack.Seq);
        var ackItem = Assert.Single(ack.Items);
        Assert.Equal(0xFE, ackItem.Command);
        Assert.Empty(ackItem.Data);

        var status = Assert.Single(new RoseFrameCodec().Feed(Bytes("DD 0E 02 09 04 FA AA")));
        Assert.Equal(0x0E, status.Seq);
        var statusItem = Assert.Single(status.Items);
        Assert.Equal(0x09, statusItem.Command);
        Assert.Equal(new byte[] { 0x04 }, statusItem.Data);
    }

    [Fact]
    public void Codec_DecodesRealBatchCaptureVerbatim()
    {
        byte[] capture = Bytes(
            "DD 00 04 0D 01 06 00 04 0C 64 64 63 02 09 01 02 2C 05 02 2D 03 " +
            "02 2A 01 02 0E 00 02 32 01 02 2B 00 02 2F 00 15 01 01 04 02 01 " +
            "03 02 04 07 05 00 11 05 12 01 13 03 14 08 15 00 02 07 01 02 31 " +
            "00 02 2E 03 05 36 01 01 01 01 C3 AA");
        Assert.Equal(75, capture.Length);
        var frame = Assert.Single(new RoseFrameCodec().Feed(capture));
        Assert.Equal(0x00, frame.Seq);
        Assert.Equal(
            new byte[] { 0x0D, 0x0C, 0x09, 0x2C, 0x2D, 0x2A, 0x0E, 0x32, 0x2B, 0x2F, 0x01, 0x07, 0x31, 0x2E, 0x36 },
            frame.Items.Select(i => i.Command));
        Assert.Equal(new byte[] { 0x01, 0x06, 0x00 }, frame.Items[0].Data);
        Assert.Equal(new byte[] { 0x64, 0x64, 0x63 }, frame.Items[1].Data);
        Assert.Equal(new byte[] { 0x01 }, frame.Items[2].Data);
        Assert.Equal(new byte[] { 0x05 }, frame.Items[3].Data);
        Assert.Equal(new byte[] { 0x01 }, frame.Items[5].Data);
        Assert.Equal(new byte[] { 0x00 }, frame.Items[6].Data);
        Assert.Equal(20, frame.Items[10].Data.Length);
        Assert.Equal(new byte[] { 0x01, 0x01, 0x01, 0x01 }, frame.Items[14].Data);
    }

    [Fact]
    public void Codec_HandlesChunkingStickyGarbageBadChecksumAndBadLength()
    {
        byte[] ack = Bytes("DD 0F 01 FE EB AA");
        byte[] status = Bytes("DD 0E 02 09 04 FA AA");

        var split = new RoseFrameCodec();
        Assert.Empty(split.Feed(status.AsSpan(0, 3)));
        var decoded = Assert.Single(split.Feed(status.AsSpan(3)));
        Assert.Equal(0x09, Assert.Single(decoded.Items).Command);

        var sticky = new RoseFrameCodec();
        Assert.Equal(2, sticky.Feed([.. status, .. ack]).Count);

        var withGarbage = new RoseFrameCodec();
        var garbage = Assert.Single(withGarbage.Feed([0x11, 0x22, 0x33, .. status]));
        Assert.Equal(0x09, Assert.Single(garbage.Items).Command);

        var corrupted = new RoseFrameCodec();
        byte[] badChecksum = Bytes("DD 0F 01 FE 00 AA");
        var recovered = Assert.Single(corrupted.Feed([.. badChecksum, .. status]));
        Assert.Equal(0x0E, recovered.Seq);
        Assert.Equal(new byte[] { 0x04 }, Assert.Single(recovered.Items).Data);

        var badLength = new RoseFrameCodec();
        Assert.Empty(badLength.Feed(Bytes("DD 00 00 00 00 AA")));
        Assert.Empty(badLength.Feed(Bytes("DD 00 41 01 02")));
        var afterBadLength = Assert.Single(badLength.Feed(status));
        Assert.Equal(0x0E, afterBadLength.Seq);

        var oversized = new List<byte> { 0xDD, 0x00 };
        for (int i = 0; i < 4; i++)
        {
            oversized.Add(64);
            oversized.Add(0x01);
            oversized.AddRange(new byte[63]);
        }
        oversized.Add(0x00);
        oversized.Add(0xAA);
        var capped = new RoseFrameCodec();
        var afterOversized = Assert.Single(capped.Feed([.. oversized, .. status]));
        Assert.Equal(0x0E, afterOversized.Seq);
    }

    [Fact]
    public void Codec_ResyncsOnCorruptedChecksumByteAndParsesEmbeddedHeaderBytes()
    {
        byte[] valid = Bytes("DD 0E 02 09 04 FA AA");
        // Checksum byte 0x05 lies in 1..64 and must not be mistaken for another LTV length.
        byte[] badChecksum = Bytes("DD 0F 01 FE 05 AA");
        var resynced = Assert.Single(new RoseFrameCodec().Feed([.. badChecksum, .. valid]));
        Assert.Equal(0x0E, resynced.Seq);
        Assert.Equal(new byte[] { 0x04 }, Assert.Single(resynced.Items).Data);

        byte[] embedded = Rx(0x07, (0x01, [0xDD, 0xAA, 0x05]), (0x2A, [0x01]));
        var parsed = Assert.Single(new RoseFrameCodec().Feed(embedded));
        Assert.Equal(2, parsed.Items.Count);
        Assert.Equal(0x01, parsed.Items[0].Command);
        Assert.Equal(new byte[] { 0xDD, 0xAA, 0x05 }, parsed.Items[0].Data);
        Assert.Equal(0x2A, parsed.Items[1].Command);
        Assert.Equal(new byte[] { 0x01 }, parsed.Items[1].Data);
    }

    [Fact]
    public async Task Session_ReadsBatchAndOpensConfirmedCapabilities()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        Assert.Equal("160", store.Current.Firmware!.Value.Version);
        Assert.Equal(100, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(100, store.Current.Battery.Right!.Value.Level);
        Assert.Equal(99, store.Current.Battery.Case!.Value.Level);
        Assert.Null(store.Current.Battery.Left.Value.IsCharging);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
        Assert.Equal("1", store.Current.Equalizer!.Value.ActivePresetId);
        Assert.False(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);

        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.True(profile.NoiseConfirmed);
        Assert.True(profile.AncLevelConfirmed);
        Assert.True(profile.EqConfirmed);
        Assert.True(profile.GameConfirmed);
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellation, false));
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellationLevel, false));
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.Equalizer, false));
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.GamingMode, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.ChargingStatus, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.AdaptiveNoiseCancellation, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.CustomEqualizer, false));
        Assert.Equal(new[] { DeviceToggle.GamingMode }, profile.Toggles);
        Assert.Equal(6, profile.NoiseControlOptions.Count);
        Assert.Equal(3, profile.EqualizerPresets.Count);

        Assert.Equal(new byte[] { 0xFA, 0x0D, 0x0C, 0x09, 0x2C, 0x2A, 0x0E }, device.Received[0].Payload);
        Assert.Equal(0x00, device.Received[0].Seq);
    }

    [Fact]
    public async Task Session_FailureLeavesCapabilitiesUnconfirmed()
    {
        var device = new FakeRoseDevice { Silent = true };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.False(await controller.InitializeAsync(Ct));

        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.False(profile.NoiseConfirmed);
        Assert.False(profile.AncLevelConfirmed);
        Assert.False(profile.EqConfirmed);
        Assert.False(profile.GameConfirmed);
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellation, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellationLevel, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.Equalizer, false));
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.GamingMode, false));
        Assert.Empty(profile.NoiseControlOptions);
        Assert.Empty(profile.EqualizerPresets);
        Assert.Empty(profile.Toggles);
        Assert.Null(store.Current.Battery.Left);
        Assert.Null(store.Current.NoiseControl);
        Assert.Null(store.Current.Equalizer);
        Assert.Null(store.Current.Firmware);

        Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct)).Status);
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("0", Ct)).Status);
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
    }

    [Fact]
    public async Task Battery_OutOfRangeComponentsAreIgnored()
    {
        var device = new FakeRoseDevice { Battery = [0, 101, 255] };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Null(store.Current.Battery.Left);
        Assert.Null(store.Current.Battery.Right);
        Assert.Null(store.Current.Battery.Case);

        device.Battery = [55, 0, 88];
        Assert.True((await controller.RefreshAsync(Ct)).IsSuccess);
        Assert.Equal(55, store.Current.Battery.Left!.Value.Level);
        Assert.Null(store.Current.Battery.Right);
        Assert.Equal(88, store.Current.Battery.Case!.Value.Level);

        device.Battery = [0, 0, 0];
        Assert.True((await controller.RefreshAsync(Ct)).IsSuccess);
        Assert.Equal(55, store.Current.Battery.Left!.Value.Level);
        Assert.Null(store.Current.Battery.Right);
        Assert.Equal(88, store.Current.Battery.Case!.Value.Level);

        device.Battery = [101, 255, 99];
        Assert.True((await controller.RefreshAsync(Ct)).IsSuccess);
        Assert.Equal(55, store.Current.Battery.Left!.Value.Level);
        Assert.Null(store.Current.Battery.Right);
        Assert.Equal(99, store.Current.Battery.Case!.Value.Level);
    }

    [Fact]
    public async Task UnknownWireValuesDoNotConfirmCapabilities()
    {
        var device = new FakeRoseDevice { NoiseMode = 0x00, AncLevel = 0x00, Eq = 0x03, Game = 0x02 };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.False(profile.NoiseConfirmed);
        Assert.False(profile.AncLevelConfirmed);
        Assert.False(profile.EqConfirmed);
        Assert.False(profile.GameConfirmed);
        Assert.Null(store.Current.NoiseControl);
        Assert.Null(store.Current.Equalizer);
        Assert.False(store.Current.Toggles.ContainsKey(DeviceToggle.GamingMode));
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct)).Status);
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("0", Ct)).Status);
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
    }

    [Fact]
    public async Task UnknownWireValuesAndCommandsDoNotMutateStore()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int writes = device.Received.Count;

        device.Push(0x09, 0x7F);
        device.Push(0x2C, 0x00);
        device.Push(0x2A, 0x03);
        device.Push(0x0E, 0x02);
        device.Push(0xFE);
        device.Push(0x0D, 0x01);
        device.Push(0x0C, 0x64, 0x64);
        device.Push(0x01, 0x01, 0x04, 0x02, 0x01);
        device.Push(0x36, 0x01, 0x01, 0x01, 0x01);
        Assert.True((await controller.RefreshAsync(Ct)).IsSuccess);

        Assert.Equal(writes + 1, device.Received.Count);
        Assert.Equal(new byte[] { 0xFA, 0x0D, 0x0C, 0x09, 0x2C, 0x2A, 0x0E }, device.Received[^1].Payload);
        Assert.Equal("160", store.Current.Firmware!.Value.Version);
        Assert.Equal(100, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
        Assert.Equal("1", store.Current.Equalizer!.Value.ActivePresetId);
        Assert.False(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
    }

    [Fact]
    public async Task UnsolicitedPushUpdatesState()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        device.Push(0x09, 0x03);
        device.Push(0x0C, 0x41, 0x42, 0x43);
        device.Push(0x0E, 0x01);
        device.Push(0x2A, 0x02);
        device.Push(0x0D, 0x01, 0x02, 0x0A);
        await Wait(() => store.Current.NoiseControl?.Value == new NoiseControlState(NoiseControlMode.Transparency)
            && store.Current.Battery.Left?.Value.Level == 65
            && store.Current.Battery.Right?.Value.Level == 66
            && store.Current.Battery.Case?.Value.Level == 67
            && store.Current.Toggles.TryGetValue(DeviceToggle.GamingMode, out var game) && game.Value
            && store.Current.Equalizer?.Value.ActivePresetId == "2"
            && store.Current.Firmware?.Value.Version == "1.2.10");
        Assert.Equal(StateSource.DeviceNotification, store.Current.NoiseControl!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Battery.Left!.Source);

        device.Push(0x09, 0x01);
        device.Push(0x2C, 0x03);
        await Wait(() => store.Current.NoiseControl?.Value == new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"));
    }

    [Fact]
    public async Task NoiseModes_WriteAndConfirmByReadback()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var cases = new (NoiseControlState State, byte Wire)[]
        {
            (new(NoiseControlMode.Off), 0x02),
            (new(NoiseControlMode.Transparency), 0x03),
            (new(NoiseControlMode.NoiseCancellation, "anti-wind"), 0x04),
        };
        foreach (var (state, wire) in cases)
        {
            int mark = device.Received.Count;
            var result = await controller.SetNoiseControlAsync(state, Ct);
            Assert.True(result.IsSuccess, result.Detail);
            Assert.Equal(wire, device.NoiseMode);
            Assert.Equal(state, store.Current.NoiseControl!.Value);
            Assert.Equal(StateSource.CommandConfirmation, store.Current.NoiseControl!.Source);
            var frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
            Assert.Equal(2, frames.Count);
            Assert.Equal(new byte[] { 0x09, wire }, frames[0]);
            Assert.Equal(new byte[] { 0xFA, 0x09 }, frames[1]);
        }
    }

    [Fact]
    public async Task AncLevel_ConfirmsLevelAndSwitchesFromOff()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);

        int mark = device.Received.Count;
        var medium = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), Ct);
        Assert.True(medium.IsSuccess, medium.Detail);
        Assert.Equal(0x03, device.AncLevel);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), store.Current.NoiseControl!.Value);
        var frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(2, frames.Count);
        Assert.Equal(new byte[] { 0x2C, 0x03 }, frames[0]);
        Assert.Equal(new byte[] { 0xFA, 0x09, 0x2C }, frames[1]);

        // The same level is still written and read back rather than short-circuited.
        mark = device.Received.Count;
        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), Ct)).IsSuccess);
        frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(2, frames.Count);
        Assert.Equal(new byte[] { 0x2C, 0x03 }, frames[0]);

        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "light"), Ct)).IsSuccess);
        Assert.Equal(0x01, device.AncLevel);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "light"), store.Current.NoiseControl!.Value);
        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), Ct)).IsSuccess);
        Assert.Equal(0x05, device.AncLevel);

        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct)).IsSuccess);
        Assert.Equal(0x02, device.NoiseMode);
        mark = device.Received.Count;
        var fromOff = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), Ct);
        Assert.True(fromOff.IsSuccess, fromOff.Detail);
        Assert.Equal(0x01, device.NoiseMode);
        Assert.Equal(0x03, device.AncLevel);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), store.Current.NoiseControl!.Value);
        frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(4, frames.Count);
        Assert.Equal(new byte[] { 0x09, 0x01 }, frames[0]);
        Assert.Equal(new byte[] { 0xFA, 0x09 }, frames[1]);
        Assert.Equal(new byte[] { 0x2C, 0x03 }, frames[2]);
        Assert.Equal(new byte[] { 0xFA, 0x09, 0x2C }, frames[3]);
    }

    [Fact]
    public async Task Equalizer_WritesAndConfirmsPresets()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal("1", store.Current.Equalizer!.Value.ActivePresetId);

        var cases = new (string Id, byte Wire)[] { ("0", 0x00), ("2", 0x02), ("1", 0x01) };
        foreach (var (id, wire) in cases)
        {
            int mark = device.Received.Count;
            var result = await controller.SetEqualizerPresetAsync(id, Ct);
            Assert.True(result.IsSuccess, result.Detail);
            Assert.Equal(wire, device.Eq);
            Assert.Equal(id, store.Current.Equalizer!.Value.ActivePresetId);
            Assert.Equal((int)wire, store.Current.Equalizer!.Value.RawPresetValue);
            Assert.Equal(StateSource.CommandConfirmation, store.Current.Equalizer!.Source);
            var frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
            Assert.Equal(2, frames.Count);
            Assert.Equal(new byte[] { 0x2A, wire }, frames[0]);
            Assert.Equal(new byte[] { 0xFA, 0x2A }, frames[1]);
        }
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("3", Ct)).Status);
    }

    [Fact]
    public async Task GamingMode_WritesAndConfirms()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        int mark = device.Received.Count;
        var on = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        Assert.True(on.IsSuccess, on.Detail);
        Assert.Equal(0x01, device.Game);
        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        var frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(2, frames.Count);
        Assert.Equal(new byte[] { 0x0E, 0x01 }, frames[0]);
        Assert.Equal(new byte[] { 0xFA, 0x0E }, frames[1]);

        mark = device.Received.Count;
        var off = await controller.SetToggleAsync(DeviceToggle.GamingMode, false, Ct);
        Assert.True(off.IsSuccess, off.Detail);
        Assert.Equal(0x00, device.Game);
        Assert.False(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(new byte[] { 0x0E, 0x00 }, frames[0]);
        Assert.Equal(new byte[] { 0xFA, 0x0E }, frames[1]);

        mark = device.Received.Count;
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetToggleAsync(DeviceToggle.Ldac, true, Ct)).Status);
        Assert.Equal(mark, device.Received.Count);
    }

    [Fact]
    public async Task AckOnlyWithoutMatchingReadbackIsRejectedAndRolledBack()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        device.ApplyWrites = false;

        var noise = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Transparency), Ct);
        Assert.Equal(CommandStatus.Rejected, noise.Status);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
        Assert.NotEqual(StateSource.Optimistic, store.Current.NoiseControl!.Source);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError?.Status);
        Assert.Contains(device.Received, r => r.Payload.SequenceEqual(new byte[] { 0x09, 0x03 }));

        var eq = await controller.SetEqualizerPresetAsync("2", Ct);
        Assert.Equal(CommandStatus.Rejected, eq.Status);
        Assert.Equal("1", store.Current.Equalizer!.Value.ActivePresetId);
        Assert.NotEqual(StateSource.Optimistic, store.Current.Equalizer!.Source);
        Assert.Empty(store.Current.PendingCommands);

        var game = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        Assert.Equal(CommandStatus.Rejected, game.Status);
        Assert.False(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.NotEqual(StateSource.Optimistic, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task ReadbackTimeoutReturnsTimeoutAndRollsBack()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        device.SilenceQueries = true;

        var result = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct);
        Assert.Equal(CommandStatus.Timeout, result.Status);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
        Assert.Equal(StateSource.QueryResponse, store.Current.NoiseControl!.Source);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(CommandStatus.Timeout, store.Current.LastError?.Status);
        Assert.True(controller.Closed.IsCompleted);
    }

    [Fact]
    public async Task TopLevelAncPreservesConfirmedLevel()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), Ct)).IsSuccess);
        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct)).IsSuccess);
        Assert.Equal(0x02, device.NoiseMode);
        int mark = device.Received.Count;
        var result = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation), Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(0x01, device.NoiseMode);
        Assert.Equal(0x03, device.AncLevel);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), store.Current.NoiseControl!.Value);
        var frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(4, frames.Count);
        Assert.Equal(new byte[] { 0x09, 0x01 }, frames[0]);
        Assert.Equal(new byte[] { 0xFA, 0x09 }, frames[1]);
        Assert.Equal(new byte[] { 0x2C, 0x03 }, frames[2]);
        Assert.Equal(new byte[] { 0xFA, 0x09, 0x2C }, frames[3]);

        mark = device.Received.Count;
        var again = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation), Ct);
        Assert.True(again.IsSuccess, again.Detail);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), store.Current.NoiseControl!.Value);
        frames = device.Received.Skip(mark).Select(r => r.Payload).ToList();
        Assert.Equal(2, frames.Count);
        Assert.Equal(new byte[] { 0x2C, 0x03 }, frames[0]);
    }

    [Fact]
    public async Task DelayedReadbackIsConfirmedWithinWindow()
    {
        var device = new FakeRoseDevice { StaleReadbacks = 1 };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int mark = device.Received.Count;

        var result = await controller.SetEqualizerPresetAsync("2", Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(0x02, device.Eq);
        Assert.Equal("2", store.Current.Equalizer!.Value.ActivePresetId);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Equalizer!.Source);
        int readbacks = device.Received.Skip(mark).Count(r => r.Payload.SequenceEqual(new byte[] { 0xFA, 0x2A }));
        Assert.True(readbacks >= 2, $"expected at least two read-backs, got {readbacks}");
    }

    [Fact]
    public async Task TwoStepAncWritePartialFailureRollsBackToRealState()
    {
        var device = new FakeRoseDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.True((await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.Off), Ct)).IsSuccess);
        device.IgnoredWrites.Add(0x2C);

        var result = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(0x01, device.NoiseMode);
        Assert.Equal(0x05, device.AncLevel);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
        Assert.NotEqual(StateSource.Optimistic, store.Current.NoiseControl!.Source);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError?.Status);
    }

    [Fact]
    public async Task RefreshConfirmsAncLevelThatStartupOmitted()
    {
        var device = new FakeRoseDevice { RespondAncLevel = false };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.True(profile.NoiseConfirmed);
        Assert.False(profile.AncLevelConfirmed);
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellationLevel, false));
        Assert.Contains(profile.NoiseControlOptions, o => o is { Mode: NoiseControlMode.NoiseCancellation, LevelId: null });

        device.RespondAncLevel = true;
        Assert.True((await controller.RefreshAsync(Ct)).IsSuccess);
        profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.True(profile.AncLevelConfirmed);
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellationLevel, false));
        Assert.Contains(profile.NoiseControlOptions, o => o is { Mode: NoiseControlMode.NoiseCancellation, LevelId: "deep" });
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), store.Current.NoiseControl!.Value);
    }

    [Fact]
    public async Task UnsolicitedPushConfirmsEqualizerThatStartupOmitted()
    {
        var device = new FakeRoseDevice { RespondEq = false };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.False(profile.EqConfirmed);
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.Equalizer, false));
        Assert.Empty(profile.EqualizerPresets);
        Assert.Null(store.Current.Equalizer);

        device.Push(0x2A, 0x02);
        await Wait(() => store.Current.Equalizer?.Value.ActivePresetId == "2");
        profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.True(profile.EqConfirmed);
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.Equalizer, false));
        Assert.Equal(3, profile.EqualizerPresets.Count);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Equalizer!.Source);
    }

    [Fact]
    public async Task ReconnectReReadsStateCleanly()
    {
        var store = NewStore();
        var first = new FakeRoseDevice { Battery = [80, 70, 60], NoiseMode = 0x03, Eq = 0x02, Game = 0x01 };
        await using (var session = Open(first, store))
        {
            Assert.True(await session.InitializeAsync(Ct));
            Assert.Equal(80, store.Current.Battery.Left!.Value.Level);
            Assert.Equal(NoiseControlMode.Transparency, store.Current.NoiseControl!.Value.Mode);
            Assert.Equal("2", store.Current.Equalizer!.Value.ActivePresetId);
            Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        }

        var second = new FakeRoseDevice
        {
            Battery = [20, 30, 40], NoiseMode = 0x01, AncLevel = 0x03, Eq = 0x00, Game = 0x00,
            FirmwareMajor = 0x02, FirmwareMinor = 0x00, FirmwarePatch = 0x01,
        };
        await using (var session = Open(second, store))
        {
            Assert.True(await session.InitializeAsync(Ct));
            Assert.Equal("201", store.Current.Firmware!.Value.Version);
            Assert.Equal(20, store.Current.Battery.Left!.Value.Level);
            Assert.Equal(30, store.Current.Battery.Right!.Value.Level);
            Assert.Equal(40, store.Current.Battery.Case!.Value.Level);
            Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, "medium"), store.Current.NoiseControl!.Value);
            Assert.Equal("0", store.Current.Equalizer!.Value.ActivePresetId);
            Assert.False(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
            var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
            Assert.True(profile.NoiseConfirmed && profile.AncLevelConfirmed && profile.EqConfirmed && profile.GameConfirmed);
        }
    }

    [Fact]
    public async Task ModeOnlyNoiseDeviceOffersAndWritesPlainNoiseCancellation()
    {
        var device = new FakeRoseDevice { RespondAncLevel = false };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var profile = Assert.IsType<RoseCeramicsMk2Profile>(store.Current.Profile);
        Assert.True(profile.NoiseConfirmed);
        Assert.False(profile.AncLevelConfirmed);
        Assert.False(profile.Capabilities.IsAvailable(DeviceCapability.NoiseCancellationLevel, false));
        Assert.Contains(profile.NoiseControlOptions, o => o is { Mode: NoiseControlMode.NoiseCancellation, LevelId: null });
        Assert.Equal(CommandStatus.Unsupported,
            (await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation, "deep"), Ct)).Status);

        var result = await controller.SetNoiseControlAsync(new NoiseControlState(NoiseControlMode.NoiseCancellation), Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(0x01, device.NoiseMode);
        Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation), store.Current.NoiseControl!.Value);
    }

    [Fact]
    public void Localization_ContainsRoseEqKeysAndSharedNoiseKeysInAllLanguages()
    {
        string[] languages = ["en-US", "zh-CN", "ja-JP"];
        var roseKeys = new Dictionary<string, string>
        {
            ["Rose_Eq_Hifi"] = "HIFI",
            ["Rose_Eq_Pop"] = "POP",
            ["Rose_Eq_Rock"] = "ROCK",
        };
        string[] sharedKeys =
        [
            "NoiseMode_Off", "NoiseMode_NoiseCancellation", "NoiseMode_Transparency",
            "NoiseLevel_Deep", "NoiseLevel_Medium", "NoiseLevel_Light", "NoiseLevel_AntiWind",
        ];
        foreach (string language in languages)
        {
            string path = RepoPath($"src/EncoDeck.App/Strings/{language}/Resources.resw");
            var entries = XDocument.Load(path).Root!.Elements("data")
                .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")!.Value);
            foreach (var (key, expected) in roseKeys)
            {
                Assert.True(entries.TryGetValue(key, out string? actual), $"{language} is missing {key}");
                Assert.Equal(expected, actual);
            }
            foreach (string key in sharedKeys)
                Assert.True(entries.ContainsKey(key), $"{language} is missing {key}");
        }
    }

    private static string RepoPath(string relative, [CallerFilePath] string sourceFile = "")
    {
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFile)!, "..", "..", ".."));
        return Path.Combine(root, relative);
    }

    /// <summary>System clock with short timers and elapsed-time scaling, so read-back windows stay fast in tests.</summary>
    private sealed class RoseFastTime : TimeProvider
    {
        private const int Factor = 50;

        public override long GetTimestamp() => Environment.TickCount64 * Factor;

        public override long TimestampFrequency => 1000;

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            TimeProvider.System.CreateTimer(callback, state, Scale(dueTime), Scale(period));

        private static TimeSpan Scale(TimeSpan span) =>
            span <= TimeSpan.Zero || span >= TimeSpan.FromSeconds(5)
                ? span
                : TimeSpan.FromMilliseconds(Math.Max(1, span.TotalMilliseconds / Factor));
    }
}

/// <summary>
/// Emulates ROSE Ceramics MK2 over <see cref="FakeByteChannel"/>: answers only the verified command ids,
/// ACKs known writes (optionally without applying them), and stays silent for everything else.
/// </summary>
internal sealed class FakeRoseDevice : IDuplexByteChannel
{
    private readonly Lock _gate = new();
    private readonly List<(byte Seq, byte[] Payload)> _received = [];

    public FakeByteChannel Inner { get; } = new();

    public string Description => "fake rose ceramics mk2";

    public bool Silent { get; set; }
    public bool SilenceQueries { get; set; }
    public bool AckWrites { get; set; } = true;
    public bool ApplyWrites { get; set; } = true;
    public bool RespondAncLevel { get; set; } = true;
    public bool RespondEq { get; set; } = true;
    public int StaleReadbacks { get; set; }
    public HashSet<byte> IgnoredWrites { get; } = [];

    public byte FirmwareMajor { get; set; } = 0x01;
    public byte FirmwareMinor { get; set; } = 0x06;
    public byte FirmwarePatch { get; set; } = 0x00;
    public byte[] Battery { get; set; } = [100, 100, 99];
    public byte NoiseMode { get; set; } = 0x01;
    public byte AncLevel { get; set; } = 0x05;
    public byte Eq { get; set; } = 0x01;
    public byte Game { get; set; } = 0x00;

    private (byte Command, byte Value)? _pendingWrite;
    private int _staleLeft;

    public IReadOnlyList<(byte Seq, byte[] Payload)> Received
    {
        get { lock (_gate) return [.. _received]; }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await Inner.WriteAsync(data, cancellationToken);
        var span = data.Span;
        if (span.Length < 5 || span[0] != 0xFF || span[^1] != 0xAA) return;
        byte seq = span[1];
        int len = span[2];
        if (len < 1 || span.Length != len + 5) return;
        byte[] payload = span.Slice(3, len).ToArray();
        int sum = 0xFF + seq + len + payload.Sum(b => (int)b);
        if ((byte)(sum & 0xFF) != span[^2]) return;
        lock (_gate) _received.Add((seq, payload));
        if (Silent) return;
        Handle(seq, payload);
    }

    private void Handle(byte seq, byte[] payload)
    {
        if (payload.Length == 0) return;
        if (payload[0] == 0xFA && payload.Length >= 2)
        {
            if (SilenceQueries) return;
            var items = new List<RoseLtv>();
            foreach (byte id in payload.AsSpan(1))
            {
                switch (id)
                {
                    case 0x0D:
                        items.Add(new RoseLtv(0x0D, [FirmwareMajor, FirmwareMinor, FirmwarePatch]));
                        break;
                    case 0x0C:
                        items.Add(new RoseLtv(0x0C, [.. Battery]));
                        break;
                    case 0x09:
                        items.Add(new RoseLtv(0x09, [NoiseMode]));
                        break;
                    case 0x2C when RespondAncLevel:
                        items.Add(new RoseLtv(0x2C, [AncLevel]));
                        break;
                    case 0x2A when RespondEq:
                        items.Add(new RoseLtv(0x2A, [Eq]));
                        break;
                    case 0x0E:
                        items.Add(new RoseLtv(0x0E, [Game]));
                        break;
                }
            }
            if (items.Count > 0) Reply(seq, [.. items]);
            if (_pendingWrite is { } pending && payload.AsSpan(1).Contains(pending.Command))
            {
                if (_staleLeft > 0) _staleLeft--;
                if (_staleLeft == 0)
                {
                    ApplyWrite(pending.Command, pending.Value);
                    _pendingWrite = null;
                }
            }
            return;
        }
        if (payload.Length != 2) return;
        byte command = payload[0];
        byte value = payload[1];
        switch (command)
        {
            case 0x09 or 0x2C or 0x2A or 0x0E:
                if (AckWrites) Reply(seq, new RoseLtv(0xFE, []));
                if (!ApplyWrites || IgnoredWrites.Contains(command)) break;
                if (StaleReadbacks > 0)
                {
                    _pendingWrite = (command, value);
                    _staleLeft = StaleReadbacks;
                }
                else
                {
                    ApplyWrite(command, value);
                }
                break;
        }
    }

    private void ApplyWrite(byte command, byte value)
    {
        switch (command)
        {
            case 0x09 when value is >= 0x01 and <= 0x04:
                NoiseMode = value;
                break;
            case 0x2C when value is 0x01 or 0x03 or 0x05:
                AncLevel = value;
                break;
            case 0x2A when value <= 2:
                Eq = value;
                break;
            case 0x0E when value <= 1:
                Game = value;
                break;
        }
    }

    public void Reply(byte seq, params RoseLtv[] items)
    {
        var frame = new List<byte> { 0xDD, seq };
        foreach (var item in items)
        {
            frame.Add((byte)(1 + item.Data.Length));
            frame.Add(item.Command);
            frame.AddRange(item.Data);
        }
        byte sum = 0;
        foreach (byte b in frame) sum = unchecked((byte)(sum + b));
        frame.Add(sum);
        frame.Add(0xAA);
        Inner.Receive([.. frame]);
    }

    public void Push(byte command, params byte[] data) => Reply(0x00, new RoseLtv(command, data));

    public void Close() => Inner.RemoteClose();

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => Inner.ReadAsync(buffer, cancellationToken);

    public ValueTask DisposeAsync() => Inner.DisposeAsync();
}
