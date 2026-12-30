// SPDX-License-Identifier: GPL-3.0-only
// Fixtures: W820NB Double Gold request/response frames from mEDIFIER doc/KnownCommands/W820NB_Double_Gold.txt
// (https://github.com/wh201906/mEDIFIER, 10056b5, MIT, Copyright (c) 2023 Self Not Found; MIT notice in
// THIRD_PARTY_NOTICES.md); W860NB PRO, 花再 Evo Pro and FitBuds Turbo frames from HyperEars
// docs/edifier-bes-protocol.md (https://github.com/silverpoetry/HyperEars, 361d279, GPL-3.0-only);
// X5 Pro noise group from BudsLink deviceConfigs/X5Pro.js (https://github.com/maniacx/BudsLink, ba3160d, GPL-3.0);
// W830NB frames from devicePEQ bluetooth_tools/cli_tools/EDIFIER_W830NB_FINDINGS.md (https://github.com/jeromeof/devicePEQ, 0617f38, 0BSD).
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Brands.Edifier;
using EncoDeck.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Tests.Protocol.Edifier;

public sealed class EdifierSettingsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

    private static DeviceIdentity Device(string name) => new("dev-edifier", name, new BluetoothAddress(0x0011223344AA));

    private static EdifierProfile Match(string name) =>
        Assert.IsType<EdifierProfile>(new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(Device(name)));

    private const string FreePro = "漫步者•花再 Free Pro";

    // #37: synthetic responses exercise the existing wire layouts, not a capture from product 605.
    [Theory]
    [InlineData("EDIFIER AtomMax2.0")]
    [InlineData("Atom Max 2.0")]
    [InlineData("漫步者 Atom Max 2.0")]
    public void AtomMax2_IsAnOverEarModelWithBothTransports(string name)
    {
        var profile = Match(name);
        Assert.Equal("edifier-605", profile.ModelId);
        Assert.Equal(DeviceForm.Headphones, profile.Form);
        Assert.Equal([EdifierConstants.SppServiceId, new Guid("48098903-1a48-11e9-ab14-d663bd873d93")], profile.ControlServiceUuids);
        Assert.Empty(profile.NoiseControlOptions);
        Assert.Empty(profile.Toggles);
        Assert.NotEqual(profile.ModelId, Match("EDIFIER Atom Max").ModelId);
        Assert.NotEqual(profile.ModelId, Match("EDIFIER Atom Max 2.0 Pro").ModelId);
    }

    [Theory]
    [InlineData(true, true, "1B 06", "1B 01")]
    [InlineData(true, false, "10 05", "10 01")]
    [InlineData(true, true, "17 03", "17 01")]
    [InlineData(false, false, "01 06", "02")]
    public async Task AtomMax2_UsesSingleBatteryAndOnlyTheReportedNoiseLayout(bool v2, bool xor, string off, string on)
    {
        var device = new FakeEdifier(Hex(off), v2, xor) { Battery = [72, 1] };
        await RunAsync("EDIFIER AtomMax2.0", device, true, async (controller, store) =>
        {
            Assert.Equal(new byte[] { 0xD0, 0xCC, 0x08 }, device.Requests.Select(r => r.Command));
            Assert.All(device.Written, frame => Assert.NotEqual(EdifierConstants.QueryTwsState, frame[2]));
            Assert.Equal(72, store.Current.Battery.Left?.Value.Level);
            Assert.Null(store.Current.Battery.Left?.Value.IsCharging);
            Assert.Null(store.Current.Battery.Right);
            Assert.Null(store.Current.Battery.Case);
            Assert.Equal(NoiseControlMode.Off, store.Current.NoiseControl?.Value.Mode);
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal(CapabilitySupport.Experimental, profile.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
            Assert.All(profile.NoiseControlOptions, option => Assert.Equal(CapabilitySupport.Experimental, option.Support));
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation), Ct)).IsSuccess);
            Assert.Equal(Hex(on), device.Last(0xC1));
            Assert.True((await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).IsSuccess);
            Assert.Equal(new byte[] { 0xC1, 0xCC, 0x09, 0x08 }, device.Requests.Skip(3).Select(r => r.Command));
        });
    }

    [Theory]
    [InlineData("1B 06", false)]
    [InlineData("1B 07", true)]
    [InlineData("10", true)]
    [InlineData("1B 05 0A", true)]
    [InlineData("01 06", true)]
    [InlineData("44 01", true)]
    public async Task AtomMax2_RequiresRecognizedRepliesAndExperimentalOptIn(string noise, bool experimental)
    {
        var device = new FakeEdifier(Hex(noise), true) { Scene = [1, 6] };
        await RunAsync("Atom Max 2.0", device, experimental, async (controller, store) =>
        {
            Assert.NotNull(store.Current.Battery.Left);
            if (experimental) Assert.Empty(store.Current.Profile!.NoiseControlOptions);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).Status);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
            Assert.Equal(3, device.Requests.Count);
        });
    }

    [Fact]
    public async Task AtomMax2_EchoWithoutAChangedReadBackIsRejected()
    {
        var device = new FakeEdifier(Hex("1B 06"), true, true) { IgnoreWrites = true };
        await RunAsync("Atom Max 2.0", device, true, async (controller, store) =>
        {
            Assert.Equal(CommandStatus.Rejected, (await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation), Ct)).Status);
            Assert.Equal(NoiseControlMode.Off, store.Current.NoiseControl?.Value.Mode);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
        });
    }

    // ---- captured frames ------------------------------------------------------------------------

    [Theory]
    [InlineData(0xC1, "03 09", "AA 03 C1 03 09 21 93")] // ambient level +3
    [InlineData(0xC1, "03 03", "AA 03 C1 03 03 21 8D")] // ambient level -3
    [InlineData(0xC1, "02", "AA 02 C1 02 21 88")] // noise cancelling
    [InlineData(0xF1, "0A 07", "AA 03 F1 0A 07 21 C8")] // button cycles all three modes
    [InlineData(0xF1, "0A 03", "AA 03 F1 0A 03 21 C4")] // standard + noise cancelling
    [InlineData(0xF0, "0A", "AA 02 F0 0A 21 BF")] // button control query
    [InlineData(0xD1, "00 05", "AA 03 D1 00 05 21 9C")] // power off after 5 min
    [InlineData(0xD1, "00 B4", "AA 03 D1 00 B4 22 4B")] // power off after 3 h
    [InlineData(0xD2, "", "AA 01 D2 21 96")] // timer off
    [InlineData(0xD3, "", "AA 01 D3 21 97")] // timer query
    [InlineData(0x09, "01", "AA 02 09 01 20 CF")] // game mode on
    [InlineData(0x08, "", "AA 01 08 20 CC")] // game mode query
    [InlineData(0xC4, "03", "AA 02 C4 03 21 8C")] // rock
    [InlineData(0xD5, "", "AA 01 D5 21 99")] // sound effect query
    public void V1Requests_MatchTheW820nbDoubleGoldCapture(int command, string payload, string wire) =>
        Assert.Equal(Hex(wire), EdifierFrameCodec.Encode((byte)command, Hex(payload)));

    [Theory]
    [InlineData("BB 03 CC 01 06 21 AA", 0xCC, "01 06")]
    [InlineData("BB 02 08 00 20 DE", 0x08, "00")]
    [InlineData("BB 03 F0 0A 06 21 D7", 0xF0, "0A 06")]
    [InlineData("BB 02 D3 00 21 A9", 0xD3, "00")]
    [InlineData("BB 03 D3 00 05 21 AF", 0xD3, "00 05")]
    [InlineData("CC 02 D1 01 21 B9", 0xD1, "01")]
    [InlineData("BB 02 D5 03 21 AE", 0xD5, "03")]
    public void V1Responses_DecodeTheW820nbDoubleGoldCapture(string wire, int command, string payload)
    {
        var frame = Assert.Single(new EdifierFrameDecoder().Feed(Hex(wire)));
        Assert.Equal(command, frame.Command);
        Assert.Equal(Hex(payload), frame.Payload);
    }

    [Fact]
    public void FreePro_PrivateSppCapture_DecodesSplitAndJoinedRepliesButNotCom3OrBadChecksums()
    {
        // Edifier Connect 8.4.39, firmware 3.0.0. The standard SPP reply is not a battery reading.
        var decoder = new EdifierFrameDecoder();
        Assert.Empty(decoder.Feed(Hex("BE 01 D0 01 00 6F BB 02 D0 55 21 FA BB 02 D0")));
        var frames = decoder.Feed(Hex("55 21 FB BB 03 CC 02 06 21 AB BB 03 C1 03 06 21 A1 " +
                                      "CC 02 C4 01 21 AC BB 02 D5 01 21 AC BB 02 08 01 20 DF"));
        Assert.Equal(new byte[] { 0xD0, 0xCC, 0xC1, 0xC4, 0xD5, 0x08 }, frames.Select(f => f.Command));
        Assert.Equal(new byte[] { 85 }, frames[0].Payload);
        Assert.Equal(Hex("02 06"), frames[1].Payload);
        Assert.Equal(Hex("03 06"), frames[2].Payload);
        Assert.All(frames.Skip(3), f => Assert.Equal(Hex("01"), f.Payload));

        // Windows hardware: 82% and an independent CC query after switching to ambient, not the C1 echo.
        var windows = decoder.Feed(Hex("BB 02 D0 52 21 F8 BB 03 CC 03 06 21 AC"));
        Assert.Equal(new byte[] { 0xD0, 0xCC }, windows.Select(f => f.Command));
        Assert.Equal(new byte[] { 82 }, windows[0].Payload);
        Assert.Equal(Hex("03 06"), windows[1].Payload);
    }

    [Fact]
    public void PowerOffTimer_ParsesOffAndMinutes()
    {
        Assert.Equal(0, EdifierDeviceController.ParsePowerOffTimer([0]));
        Assert.Equal(5, EdifierDeviceController.ParsePowerOffTimer([0, 5]));
        Assert.Equal(180, EdifierDeviceController.ParsePowerOffTimer([0, 0xB4]));
        Assert.Null(EdifierDeviceController.ParsePowerOffTimer([]));
        Assert.Null(EdifierDeviceController.ParsePowerOffTimer([0, 0, 0]));
    }

    [Fact]
    public void BesV2_XorFramesMatchTheHyperEarsCaptures()
    {
        // W860NB PRO: set wind noise (10 03), off report (10 05), battery 60 %.
        Assert.Equal(Hex("AA EC C1 00 02 B5 A6 B4"), EdifierFrameCodec.EncodeV2(0xC1, [0x10, 0x03], xor: true));
        // 花再 Evo Pro: wind noise write (1B 04).
        Assert.Equal(Hex("AA EC C1 00 02 BE A1 B8"), EdifierFrameCodec.EncodeV2(0xC1, [0x1B, 0x04], xor: true));
        // FitBuds Turbo: plaintext ANC write.
        Assert.Equal(Hex("AA EC C1 00 02 1B 01 75"), EdifierFrameCodec.EncodeV2(0xC1, [0x1B, 0x01]));

        var frames = new EdifierFrameDecoder(version2: true).Feed(Hex("BB EC CC 00 02 B5 A0 CA BB EC D0 00 01 99 11 BB EC F2 00 06 A6 C1 C7 A5 A6 B4 CC"));
        Assert.Equal(3, frames.Count);
        byte[] noise = [.. frames[0].Payload];
        EdifierFrameCodec.Xor(noise);
        Assert.Equal(new NoiseControlState(NoiseControlMode.Off), EdifierSettings.DecodeNoise(EdifierAnc.SlotW860, noise, false));
        Assert.Equal(60, frames[1].Payload[0] ^ EdifierConstants.PayloadXor);
        byte[] state = [.. frames[2].Payload];
        EdifierFrameCodec.Xor(state);
        var battery = EdifierDeviceController.ParseTwsBattery(state, DateTimeOffset.UnixEpoch, StateSource.QueryResponse)!;
        Assert.Equal(100, battery.Left?.Value.Level);
        Assert.Equal(98, battery.Right?.Value.Level);
        Assert.Null(battery.Case);
    }

    [Fact]
    public void BesV2_XorFramesMatchTheDevicePeqW830nbCapture()
    {
        // Sound-effect query and its answer (preset 0), and a preset-0 write.
        Assert.Equal(Hex("AA EC D5 00 00 6B"), EdifierFrameCodec.EncodeV2(0xD5, []));
        Assert.Equal(Hex("AA EC C4 00 01 A5 00"), EdifierFrameCodec.EncodeV2(0xC4, [0x00], xor: true));
        var frame = Assert.Single(new EdifierFrameDecoder(version2: true).Feed(Hex("BB EC D5 00 01 A5 22")));
        Assert.Equal(0xD5, frame.Command);
        Assert.Equal(0, frame.Payload[0] ^ EdifierConstants.PayloadXor);
    }

    [Fact]
    public void TwsState_CaseMarkedOfflineIsNotShown()
    {
        var online = EdifierDeviceController.ParseTwsBattery([3, 80, 70, 60, 1], DateTimeOffset.UnixEpoch, StateSource.QueryResponse)!;
        Assert.Equal(60, online.Case?.Value.Level);
        var offline = EdifierDeviceController.ParseTwsBattery([3, 80, 70, 60, 3], DateTimeOffset.UnixEpoch, StateSource.QueryResponse)!;
        Assert.Null(offline.Case);
        Assert.Equal(80, offline.Left?.Value.Level);
    }

    [Theory]
    [InlineData((int)EdifierAnc.SlotEvo, "1B 01", NoiseControlMode.NoiseCancellation, null)]
    [InlineData((int)EdifierAnc.SlotEvo, "1B 03", NoiseControlMode.NoiseCancellation, null)]
    [InlineData((int)EdifierAnc.SlotEvo, "1B 04", NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel)]
    [InlineData((int)EdifierAnc.SlotEvo, "1B 05", NoiseControlMode.Transparency, null)]
    [InlineData((int)EdifierAnc.SlotEvo, "1B 06", NoiseControlMode.Off, null)]
    [InlineData((int)EdifierAnc.SlotW860, "10 02", NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel)]
    [InlineData((int)EdifierAnc.SlotW860, "10 04", NoiseControlMode.Transparency, null)]
    [InlineData((int)EdifierAnc.SlotX5, "17 01", NoiseControlMode.NoiseCancellation, null)]
    [InlineData((int)EdifierAnc.SlotX5, "17 02", NoiseControlMode.Transparency, null)]
    [InlineData((int)EdifierAnc.SlotX5, "17 03", NoiseControlMode.Off, null)]
    [InlineData((int)EdifierAnc.V1, "03 09", NoiseControlMode.Transparency, "ambient+3")]
    [InlineData((int)EdifierAnc.V1, "01 06", NoiseControlMode.Off, null)]
    // W830NB, issue #18 recordings (comfort, broadband, deep; ambient 0 / +1 / +3 / −3; off; wind).
    [InlineData((int)EdifierAnc.SlotW830, "1B 02", NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel)]
    [InlineData((int)EdifierAnc.SlotW830, "1B 03", NoiseControlMode.NoiseCancellation, EdifierSettings.BroadbandLevel)]
    [InlineData((int)EdifierAnc.SlotW830, "1B 01", NoiseControlMode.NoiseCancellation, EdifierSettings.DeepLevel)]
    [InlineData((int)EdifierAnc.SlotW830, "1B 05 06", NoiseControlMode.Transparency, "ambient0")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 05 07", NoiseControlMode.Transparency, "ambient+1")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 05 09", NoiseControlMode.Transparency, "ambient+3")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 05 03", NoiseControlMode.Transparency, "ambient-3")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 06", NoiseControlMode.Off, null)]
    [InlineData((int)EdifierAnc.SlotW830, "1B 04", NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel)]
    public void NoiseDialects_Decode(int anc, string payload, NoiseControlMode mode, string? level) =>
        Assert.Equal(new NoiseControlState(mode, level), EdifierSettings.DecodeNoise((EdifierAnc)anc, Hex(payload), ambientLevels: true));

    [Theory]
    [InlineData((int)EdifierAnc.SlotEvo, "10 01")] // another model's slot
    [InlineData((int)EdifierAnc.SlotEvo, "1B 07")]
    [InlineData((int)EdifierAnc.SlotX5, "17 04")]
    [InlineData((int)EdifierAnc.SlotW860, "10")]
    [InlineData((int)EdifierAnc.None, "01")]
    [InlineData((int)EdifierAnc.V1, "04")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 07")]
    [InlineData((int)EdifierAnc.SlotW830, "1B 05 0A")] // ambient level outside −3…+3
    [InlineData((int)EdifierAnc.SlotW830, "10 01")]
    public void NoiseDialects_DoNotGuessUnknownValues(int anc, string payload) =>
        Assert.Null(EdifierSettings.DecodeNoise((EdifierAnc)anc, Hex(payload), ambientLevels: true));

    [Theory]
    [InlineData(NoiseControlMode.NoiseCancellation, null, 0, "1B 01")]
    [InlineData(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel, 0, "1B 02")]
    [InlineData(NoiseControlMode.NoiseCancellation, EdifierSettings.BroadbandLevel, 0, "1B 03")]
    [InlineData(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel, 0, "1B 04")]
    [InlineData(NoiseControlMode.Off, null, 0, "1B 06")]
    [InlineData(NoiseControlMode.Transparency, "ambient-2", 0, "1B 05 04")]
    [InlineData(NoiseControlMode.Transparency, null, 2, "1B 05 08")] // plain ambient keeps the last reported level
    public void W830nb_NoiseWritesMirrorTheRecordedReports(NoiseControlMode mode, string? level, int lastAmbient, string payload) =>
        Assert.Equal(Hex(payload), EdifierSettings.EncodeNoise(EdifierAnc.SlotW830, new(mode, level), false, lastAmbient));

    // ---- model matching -------------------------------------------------------------------------

    [Theory]
    [InlineData("EDIFIER W820NB Double Gold", "edifier-w820nb-double-gold")]
    [InlineData("W820NB双金标版", "edifier-w820nb-double-gold")]
    [InlineData("EDIFIER W820NB", "edifier-w820nb")]
    [InlineData("EDIFIER W860NB Pro", "edifier-w860nb-pro")]
    [InlineData("EDIFIER W830NB", "edifier-w830nb")]
    [InlineData("漫步者・花再 Evo Pro", "edifier-evo-pro")]
    [InlineData("EDIFIER FitBuds Turbo", "edifier-fitbuds-turbo")]
    [InlineData("EDIFIER FitClip Ultra", "edifier-fitclip-ultra")]
    [InlineData("EDIFIER X5 Pro", "edifier-x5-pro")]
    public void CommunityModels_MatchTheirRecordedNames(string name, string modelId) =>
        Assert.Equal(modelId, Match(name).ModelId);

    [Theory]
    [InlineData("Evo Pro")]
    [InlineData("X5 Pro")]
    public void BareNamesUsedByOtherBrands_AreNotClaimedAsCommunityModels(string name)
    {
        var match = new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(Device(name));
        Assert.True(match is null || match.ModelId is not ("edifier-evo-pro" or "edifier-x5-pro"));
    }

    [Fact]
    public void FreePro_RequiresExactBrandedNameAndOffersOnlyPrivateRfcomm()
    {
        var registry = new DeviceProfileRegistry(BuiltInProfiles.Create());
        var profile = Assert.IsType<EdifierProfile>(registry.Match(Device(FreePro)));
        Assert.Equal("edifier-182", profile.ModelId);
        Assert.Equal(DeviceForm.Headphones, profile.Form);
        Assert.Equal(new Guid("EDF00000-EDFE-DFED-FEDF-EDFEDFEDFEDF"), Assert.Single(profile.ControlServiceUuids));
        Assert.Equal(100, profile.MatchScore(Device("EDIFIER Free Pro")));
        Assert.Equal(100, profile.MatchScore(Device("花再・Free Pro")));
        Assert.Equal(0, profile.MatchScore(Device("Free Pro")));
        Assert.Equal(0, profile.MatchScore(Device("EarFun Free Pro 3")));
        Assert.Equal(0, profile.MatchScore(Device("漫步者•花再 Free Pro 2")));
        Assert.Empty(profile.NoiseControlOptions);
        Assert.Empty(profile.EqualizerPresets);
        Assert.Empty(profile.Toggles);
    }

    [Fact]
    public void Profiles_OfferNothingBeyondBatteryBeforeReadBack()
    {
        var doubleGold = Match("EDIFIER W820NB Double Gold");
        Assert.Equal(CapabilitySupport.Unknown, doubleGold.Capabilities.Get(DeviceCapability.GamingMode).Support);
        Assert.Equal(CapabilitySupport.Unknown, doubleGold.Capabilities.Get(DeviceCapability.TouchCustomization).Support);
        Assert.Empty(doubleGold.Toggles);
        Assert.Empty(doubleGold.EqualizerPresets);
        // Standard noise modes stay available for v1 headphones, as before; ambient levels wait for a read.
        Assert.Equal(3, doubleGold.NoiseControlOptions.Count);

        var w200 = Match("EDIFIER W200BT Plus");
        Assert.Empty(w200.NoiseControlOptions);
        Assert.Equal(CapabilitySupport.Unsupported, w200.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
        Assert.Equal(CapabilitySupport.Unsupported, w200.Capabilities.Get(DeviceCapability.GamingMode).Support);
        Assert.Equal(CapabilitySupport.Unsupported, Match("EDIFIER W860NB Pro").Capabilities.Get(DeviceCapability.ChargingStatus).Support);
    }

    // ---- simulated devices ----------------------------------------------------------------------

    [Fact]
    public async Task FreePro_InvalidHandshakeStopsBeforeStateQueries()
    {
        var profile = Match(FreePro);
        var store = new DeviceStateStore();
        var identity = Device(FreePro);
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile });
        var channel = new FakeByteChannel();
        var context = new ControllerContext(identity, store, () => false, NullLoggerFactory.Instance, TimeProvider.System);
        await using var controller = profile.CreateController(channel, context);
        var start = controller.InitializeAsync(Ct);
        channel.Receive(EdifierFrameCodec.Encode(0xBB, 0xD8, [0]));
        Assert.False(await start);
        Assert.Equal(Hex("AA 01 D8 21 9C"), Assert.Single(channel.Written));
        Assert.Null(store.Current.Battery.Left);
    }

    [Fact]
    public async Task FreePro_QueriesOnlyRecordedSettingsAndReadsBackEveryWrite()
    {
        var device = new FakeEdifier(Hex("02 06")) { Battery = [85] };
        await RunAsync(FreePro, device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal(new[] { "AA01D8219C", "AA01D02194", "AA01CC2190", "AA01D52199", "AA010820CC" },
                device.Written.Select(w => Convert.ToHexString(w)));
            Assert.Equal(85, store.Current.Battery.Left?.Value.Level);
            Assert.Null(store.Current.Battery.Right);
            Assert.Null(store.Current.Battery.Case);
            Assert.Equal(new[] { NoiseControlMode.NoiseCancellation, NoiseControlMode.Transparency }, profile.NoiseControlOptions.Select(o => o.Mode));
            Assert.Equal(4, profile.EqualizerPresets.Count);
            Assert.Equal(DeviceToggle.GamingMode, Assert.Single(profile.Toggles));
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Off), Ct)).Status);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, "ambient+1"), Ct)).Status);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).IsSuccess);
            Assert.Equal(NoiseControlMode.Transparency, store.Current.NoiseControl?.Value.Mode);
            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).IsSuccess);
            Assert.Equal("edifier-eq-1", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.True((await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).IsSuccess);
            Assert.True(store.Current.Toggles[DeviceToggle.GamingMode].Value);
            Assert.Equal(new[] { "AA02C1032189", "AA01CC2190", "AA02C401218A", "AA01D52199", "AA02090120CF", "AA010820CC" },
                device.Written.Skip(5).Select(w => Convert.ToHexString(w)));
        });
    }

    [Fact]
    public async Task FreePro_IgnoresUnverifiedValuesAndRejectsUnappliedWrites()
    {
        var device = new FakeEdifier(Hex("02 06")) { Battery = [0], SoundEffect = 4, IgnoreWrites = true };
        await RunAsync(FreePro, device, false, async (controller, store) =>
        {
            Assert.Null(store.Current.Battery.Left);
            Assert.Empty(store.Current.Profile!.EqualizerPresets);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).Status);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).Status);
            Assert.Equal(NoiseControlMode.NoiseCancellation, store.Current.NoiseControl?.Value.Mode);
            Assert.True(store.Current.NoiseControl!.IsConfirmed);
            Assert.Empty(store.Current.PendingCommands);
        });
    }

    [Fact]
    public async Task W820nbDoubleGold_ReadsEverySettingAndConfirmsWrites()
    {
        var device = new FakeEdifier(Hex("01 06")) { KeyMask = 6, SoundEffect = 1 };
        await RunAsync("EDIFIER W820NB Double Gold", device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal(EdifierFeatures.Noise | EdifierFeatures.AmbientLevel | EdifierFeatures.GameMode | EdifierFeatures.KeyControl
                | EdifierFeatures.PowerOffTimer | EdifierFeatures.SoundEffect, profile.Confirmed);
            Assert.Equal(10, profile.NoiseControlOptions.Count);
            Assert.Contains(DeviceToggle.GamingMode, profile.Toggles);
            Assert.Equal(4, profile.EqualizerPresets.Count);
            Assert.Equal(CapabilitySupport.Supported, profile.Capabilities.Get(DeviceCapability.TouchCustomization).Support);
            Assert.Equal(0, Timer(store));
            Assert.Equal(6, Assert.Single(store.Current.KeyFunctions!.Value).Function);
            Assert.Equal("edifier-eq-1", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(new NoiseControlState(NoiseControlMode.Off), store.Current.NoiseControl?.Value);

            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, "ambient+3"), Ct)).IsSuccess);
            Assert.Equal(Hex("03 09"), device.Last(0xC1));
            Assert.Equal("ambient+3", store.Current.NoiseControl?.Value.LevelId);

            Assert.True((await controller.SetOptionAsync(EdifierDeviceController.PowerOffOption, 180, Ct)).IsSuccess);
            Assert.Equal(Hex("00 B4"), device.Last(0xD1));
            Assert.Equal(180, Timer(store));
            Assert.True((await controller.SetOptionAsync(EdifierDeviceController.PowerOffOption, 0, Ct)).IsSuccess);
            Assert.Empty(device.Last(0xD2));
            Assert.Equal(0, Timer(store));
            // Only the official choices are written; a zero-minute set would power off at once.
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetOptionAsync(EdifierDeviceController.PowerOffOption, 7, Ct)).Status);
            Assert.DoesNotContain(device.Requests, r => r.Command == 0xD1 && r.Payload.SequenceEqual(new byte[] { 0, 0 }));

            Assert.True((await controller.SetKeyFunctionAsync(new KeyFunction(EarSide.Both, 0, GestureAction.SingleSqueeze, 5), Ct)).IsSuccess);
            Assert.Equal(Hex("0A 05"), device.Last(0xF1));
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetKeyFunctionAsync(new KeyFunction(EarSide.Both, 0, GestureAction.SingleSqueeze, 1), Ct)).Status);

            Assert.True((await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).IsSuccess);
            Assert.Equal(Hex("01"), device.Last(0x09));
            Assert.True(store.Current.Toggles[DeviceToggle.GamingMode].Value);

            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-3", Ct)).IsSuccess);
            Assert.Equal(Hex("03"), device.Last(0xC4));
            Assert.Equal("edifier-eq-3", store.Current.Equalizer?.Value.ActivePresetId);
        });
    }

    [Fact]
    public async Task W820nb_WritesTheHeadsetIgnoresAreNotReportedAsApplied()
    {
        var device = new FakeEdifier(Hex("02 06")) { IgnoreWrites = true };
        await RunAsync("EDIFIER W820NB", device, false, async (controller, store) =>
        {
            // The plain W820NB has no button control or sound effect: neither is queried.
            Assert.DoesNotContain(device.Requests, r => r.Command is 0xF0 or 0xD5);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
            Assert.False(store.Current.Toggles[DeviceToggle.GamingMode].Value);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetOptionAsync(EdifierDeviceController.PowerOffOption, 30, Ct)).Status);
            Assert.Equal(0, Timer(store));
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("edifier-eq-0", Ct)).Status);
        });
    }

    [Fact]
    public async Task W200btPlus_NeverAsksForNoiseControl()
    {
        var device = new FakeEdifier(Hex("01 06")) { SoundEffect = 0 };
        await RunAsync("EDIFIER W200BT Plus", device, false, (controller, store) =>
        {
            Assert.DoesNotContain(device.Requests, r => r.Command is 0xCC or 0xC1 or 0x08 or 0xF0);
            Assert.Equal(0, Timer(store));
            Assert.Equal("edifier-eq-0", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Empty(store.Current.Profile!.NoiseControlOptions);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task W860nbPro_SpeaksXorPayloadsAndConfirmsWindNoise()
    {
        var device = new FakeEdifier(Hex("10 05"), version2: true, xor: true) { Battery = [60] };
        await RunAsync("EDIFIER W860NB Pro", device, false, async (controller, store) =>
        {
            Assert.Equal(60, store.Current.Battery.Left?.Value.Level);
            Assert.Equal(new NoiseControlState(NoiseControlMode.Off), store.Current.NoiseControl?.Value);
            Assert.Contains(store.Current.Profile!.NoiseControlOptions, o => o.LevelId == EdifierSettings.WindLevel);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel), Ct)).IsSuccess);
            Assert.Equal(Hex("10 03"), device.Last(0xC1));
            Assert.Contains(device.Written, w => w.SequenceEqual(Hex("AA EC C1 00 02 B5 A6 B4")));
            Assert.Equal(EdifierSettings.WindLevel, store.Current.NoiseControl?.Value.LevelId);
        });
    }

    [Fact]
    public async Task W830nb_OffersTheRecordedNoiseModesAmbientLevelsAndSoundEffect()
    {
        var device = new FakeEdifier(Hex("1B 02"), version2: true, xor: true) { Battery = [65], Scene = Hex("00 06") };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            Assert.Equal(65, store.Current.Battery.Left?.Value.Level);
            Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel), store.Current.NoiseControl?.Value);
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal("edifier-w830nb", profile.ModelId);
            Assert.Equal(EdifierFeatures.Noise | EdifierFeatures.SoundEffect | EdifierFeatures.SceneMode, profile.Confirmed);
            // Off / noise cancelling / ambient, four noise sub-modes and seven ambient levels.
            Assert.Equal(14, profile.NoiseControlOptions.Count);
            Assert.Contains(profile.NoiseControlOptions, o => o.LevelId == EdifierSettings.BroadbandLevel && o.ResourceKey == "Edifier_AncBroadband");
            Assert.Equal(CapabilitySupport.Supported, profile.Capabilities.Get(DeviceCapability.NoiseCancellationLevel).Support);
            Assert.Equal(4, profile.EqualizerPresets.Count);
            Assert.Equal("edifier-eq-0", store.Current.Equalizer?.Value.ActivePresetId);
            // Issue #18 beta.3 hardware feedback confirms scene writes: no experimental opt-in needed.
            Assert.Equal(EdifierSettings.SceneMusic, Scene(store));
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
            Assert.Equal(Hex("01 06"), device.Last(0x09));

            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.BroadbandLevel), Ct)).IsSuccess);
            Assert.Equal(Hex("1B 03"), device.Last(0xC1));
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, "ambient+2"), Ct)).IsSuccess);
            Assert.Contains(device.Written, w => w.SequenceEqual(EdifierFrameCodec.EncodeV2(0xC1, [0x1B, 0x05, 0x08], xor: true)));
            Assert.Equal("ambient+2", store.Current.NoiseControl?.Value.LevelId);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Off), Ct)).IsSuccess);
            Assert.Equal(Hex("1B 06"), device.Last(0xC1));
            // Plain ambient (tray, Home) keeps the level the headset last reported.
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).IsSuccess);
            Assert.Equal(Hex("1B 05 08"), device.Last(0xC1));

            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-2", Ct)).IsSuccess);
            Assert.Equal(Hex("02"), device.Last(0xC4));
            Assert.Equal(CommandStatus.Success, (await controller.RefreshAsync(Ct)).Status);
            // The first frame is already v2 with an XOR payload: no v1 frame ever reaches the headset.
            Assert.Equal(Hex("AA EC D0 00 00 66"), device.Written[0]);
            Assert.All(device.Written, w => Assert.Equal(EdifierConstants.AppCode, w[1]));
        }, QuickPrompts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task W830nb_FollowsButtonChangesAndOffersTheScene(bool allowExperimental)
    {
        var device = new FakeEdifier(Hex("1B 05 06"), version2: true, xor: true) { Scene = Hex("02 06"), SoundEffect = 4 };
        await RunAsync("EDIFIER W830NB", device, allowExperimental, async (controller, store) =>
        {
            Assert.Equal(new NoiseControlState(NoiseControlMode.Transparency, "ambient0"), store.Current.NoiseControl?.Value);
            Assert.Equal(EdifierSettings.SceneSpatial, Scene(store));
            // The spatial scene reports sound effect 4, which is none of the four presets.
            Assert.Null(store.Current.Equalizer?.Value.ActivePresetId);

            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
            Assert.Equal(Hex("01 06"), device.Last(0x09));
            Assert.Equal(EdifierSettings.SceneGame, Scene(store));
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetOptionAsync(EdifierSettings.SceneOption, 3, Ct)).Status);

            // Changes made with the headset's button arrive unsolicited (issue #18): wind, then the music scene.
            device.Channel.Receive(EdifierFrameCodec.EncodeV2(0xCC, Xored(0x1B, 0x04), EdifierConstants.ResponseHeadBb));
            device.Channel.Receive(EdifierFrameCodec.EncodeV2(0x08, Xored(0x00, 0x06), EdifierConstants.ResponseHeadBb));
            await Task.Delay(100, Ct);
            Assert.Equal(new NoiseControlState(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel), store.Current.NoiseControl?.Value);
            Assert.Equal(EdifierSettings.SceneMusic, Scene(store));
        });

        static byte[] Xored(params byte[] payload)
        {
            EdifierFrameCodec.Xor(payload);
            return payload;
        }
    }

    private static int? Scene(DeviceStateStore store) =>
        store.Current.Options.TryGetValue(EdifierSettings.SceneOption, out var option) ? option.Value.Value : null;

    private static int SceneWrites(FakeEdifier device) => device.Requests.Count(r => r.Command == EdifierConstants.SetGameMode);

    private static int Writes(FakeEdifier device, byte command) => device.Requests.Count(r => r.Command == command);

    /// <summary>Short prompts, longer than the emulated headset's <see cref="QuickHeadsetPrompt"/>.</summary>
    private static readonly EdifierPrompts QuickPrompts = new(TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));

    private static readonly TimeSpan QuickHeadsetPrompt = TimeSpan.FromMilliseconds(400);

    [Fact]
    public async Task W830nb_NoiseModeChangesInARowWaitForTheVoicePromptInsteadOfFailing()
    {
        // Issue #18 (1.15.1): deep → comfort → deep in quick succession, the second one went unanswered.
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = QuickHeadsetPrompt };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            foreach (var level in new[] { EdifierSettings.DeepLevel, EdifierSettings.ComfortLevel, EdifierSettings.DeepLevel, EdifierSettings.WindLevel })
            {
                Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, level), Ct)).IsSuccess);
                Assert.Equal(level, store.Current.NoiseControl?.Value.LevelId);
            }
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Off), Ct)).IsSuccess);
            Assert.Equal(0, device.LostWrites);
            Assert.Equal(5, Writes(device, EdifierConstants.SetNoiseMode));
            Assert.Null(store.Current.LastError);
        }, QuickPrompts);
    }

    [Fact]
    public async Task W830nb_SoundEffectsAndMixedChangesInARowWaitForTheVoicePrompt()
    {
        // Issue #18 (1.15.1): a sound effect 1.6 s after the previous one went unanswered; one prompt holds every setting.
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = QuickHeadsetPrompt };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).IsSuccess);
            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-2", Ct)).IsSuccess);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.DeepLevel), Ct)).IsSuccess);
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-0", Ct)).IsSuccess);
            Assert.Equal("edifier-eq-0", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(0, device.LostWrites);
            Assert.Equal(3, Writes(device, EdifierConstants.SetSoundEffect));
            Assert.Null(store.Current.LastError);
        }, QuickPrompts);
    }

    [Fact]
    public async Task W830nb_ConcurrentChangesAreSentOneAfterTheOtherPrompt()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = QuickHeadsetPrompt };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            var first = controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel), Ct);
            var second = controller.SetEqualizerPresetAsync("edifier-eq-3", Ct);
            Assert.True((await first).IsSuccess);
            Assert.True((await second).IsSuccess);
            Assert.Equal(0, device.LostWrites);
        }, QuickPrompts);
    }

    [Fact]
    public async Task W830nb_AmbientLevelStepsAreNotHeldBack()
    {
        // Issue #18: ambient level steps 0.5 s apart were all applied; only mode changes are announced.
        var device = new FakeEdifier(Hex("1B 05 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = TimeSpan.FromSeconds(5) };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var level in new[] { "ambient+1", "ambient+2", "ambient-3", "ambient0" })
            {
                Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, level), Ct)).IsSuccess);
                Assert.Equal(level, store.Current.NoiseControl?.Value.LevelId);
            }
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"took {watch.Elapsed}");
            Assert.Equal(0, device.LostWrites);
        }, new EdifierPrompts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task W830nb_NoiseModeChangedWithTheButtonDelaysTheNextWrite()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = QuickHeadsetPrompt };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            device.PressNoiseButton(0x02);
            for (int i = 0; i < 40 && store.Current.NoiseControl?.Value.LevelId != EdifierSettings.ComfortLevel; i++) await Task.Delay(20, Ct);
            Assert.Equal(EdifierSettings.ComfortLevel, store.Current.NoiseControl?.Value.LevelId);

            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).IsSuccess);
            Assert.Equal(0, device.LostWrites);
            Assert.Equal(1, Writes(device, EdifierConstants.SetSoundEffect));
        }, QuickPrompts);
    }

    [Fact]
    public async Task W830nb_SceneChangesInARowWaitForTheVoicePromptInsteadOfFailing()
    {
        // Issue #18: a change right after the previous one was ignored while the headset announced the scene.
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = TimeSpan.FromSeconds(2) };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneMusic, Ct)).IsSuccess);
            Assert.Equal(EdifierSettings.SceneMusic, Scene(store));
            // The second write waited for the prompt: nothing was sent while the headset would ignore it.
            Assert.Equal(2, SceneWrites(device));
            Assert.Null(store.Current.LastError);
        });
    }

    [Fact]
    public async Task W830nb_SceneChangedWithTheButtonDelaysTheNextWrite()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), Prompt = TimeSpan.FromSeconds(2) };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            device.PressSceneButton(EdifierSettings.SceneGame);
            for (int i = 0; i < 40 && Scene(store) != EdifierSettings.SceneGame; i++) await Task.Delay(50, Ct);
            Assert.Equal(EdifierSettings.SceneGame, Scene(store));

            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneSpatial, Ct)).IsSuccess);
            Assert.Equal(EdifierSettings.SceneSpatial, Scene(store));
            Assert.Equal(1, SceneWrites(device));
        });
    }

    [Fact]
    public async Task W830nb_AnUnansweredSceneWriteIsSentOnceMore()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), IgnoreSceneWrites = 1 };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
            Assert.Equal(EdifierSettings.SceneGame, Scene(store));
            Assert.Equal(2, SceneWrites(device));
            Assert.Null(store.Current.LastError);
        });
    }

    [Fact]
    public async Task W830nb_RefusedSceneIsReportedAsUnavailableAndNotRetried()
    {
        // Issue #18, through BlueCaster: 09 02 06 answered with 16 08, the headset stays on its scene.
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06"), RefusedScene = EdifierSettings.SceneSpatial };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            var result = await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneSpatial, Ct);
            Assert.Equal(CommandStatus.Rejected, result.Status);
            Assert.Equal(EdifierDeviceController.SceneUnavailableDetail, result.Detail);
            Assert.Equal(EdifierSettings.SceneMusic, Scene(store));
            Assert.Equal(1, SceneWrites(device));
            Assert.Equal(EdifierDeviceController.SceneUnavailableDetail, store.Current.LastError?.Message);
            // The other scenes still switch.
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).IsSuccess);
        });
    }

    [Fact]
    public async Task W830nb_AllOfferedSettingsRoundTripWithoutExperimentalFeatures()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Scene = Hex("00 06") };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            foreach (var option in profile.NoiseControlOptions)
            {
                Assert.True((await controller.SetNoiseControlAsync(option.ToState(), Ct)).IsSuccess);
                // A plain mode can read back with the headset's concrete level (e.g. ANC → deep).
                Assert.True(EdifierSettings.Satisfies(store.Current.NoiseControl!.Value, option.ToState()));
                Assert.Equal(StateSource.QueryResponse, store.Current.NoiseControl.Source);
            }
            foreach (var preset in profile.EqualizerPresets)
            {
                Assert.True((await controller.SetEqualizerPresetAsync(preset.Id, Ct)).IsSuccess);
                Assert.Equal(preset.Id, store.Current.Equalizer?.Value.ActivePresetId);
            }
            foreach (int scene in new[] { EdifierSettings.SceneSpatial, EdifierSettings.SceneGame, EdifierSettings.SceneMusic })
            {
                Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, scene, Ct)).IsSuccess);
                Assert.Equal(new byte[] { (byte)scene, 6 }, device.Last(0x09));
                Assert.Equal(scene, Scene(store));
            }
            Assert.Empty(store.Current.PendingCommands);
            Assert.Null(store.Current.LastError);
        }, QuickPrompts);
    }

    [Fact]
    public async Task W830nb_IgnoredWritesKeepTheDeviceReportedSettings()
    {
        var device = new FakeEdifier(Hex("1B 05 06"), version2: true, xor: true)
        {
            Scene = Hex("00 06"), IgnoreWrites = true,
        };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            Assert.Equal(CommandStatus.Rejected, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, "ambient+3"), Ct)).Status);
            Assert.Equal(new NoiseControlState(NoiseControlMode.Transparency, "ambient0"), store.Current.NoiseControl?.Value);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetEqualizerPresetAsync("edifier-eq-3", Ct)).Status);
            Assert.Equal("edifier-eq-0", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(CommandStatus.Rejected, (await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneSpatial, Ct)).Status);
            Assert.Equal(EdifierSettings.SceneMusic, Scene(store));
            Assert.Empty(store.Current.PendingCommands);
        });
    }

    [Fact]
    public async Task W830nb_UnansweredSettingsStayHiddenAndCannotBeWritten()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Silent = [0xCC, 0xD5, 0x08] };
        await RunAsync("EDIFIER W830NB", device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Empty(profile.NoiseControlOptions);
            Assert.Empty(profile.EqualizerPresets);
            Assert.Null(Scene(store));
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, "ambient+1"), Ct)).Status);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).Status);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetOptionAsync(EdifierSettings.SceneOption, EdifierSettings.SceneGame, Ct)).Status);
            Assert.DoesNotContain(device.Requests, r => r.Command is 0xC1 or 0xC4 or 0x09);
        });
    }

    [Fact]
    public async Task EvoPro_ReadsTheCapturedStateAndOffersWindNoise()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { State = Hex("03 64 62 00 03 11") };
        await RunAsync("漫步者・花再 Evo Pro", device, false, async (controller, store) =>
        {
            Assert.Equal(100, store.Current.Battery.Left?.Value.Level);
            Assert.Equal(98, store.Current.Battery.Right?.Value.Level);
            Assert.Null(store.Current.Battery.Case);
            Assert.Equal(CapabilitySupport.Supported, store.Current.Profile!.Capabilities.Get(DeviceCapability.NoiseCancellation).Support);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel), Ct)).IsSuccess);
            Assert.Contains(device.Written, w => w.SequenceEqual(Hex("AA EC C1 00 02 BE A1 B8")));
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).IsSuccess);
            Assert.Equal(Hex("1B 05"), device.Last(0xC1));
        });
    }

    [Fact]
    public async Task FitBudsTurbo_UsesPlaintextPayloadsAndGameMode()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true) { State = Hex("03 64 64 00 03 11") };
        await RunAsync("EDIFIER FitBuds Turbo", device, false, async (controller, store) =>
        {
            Assert.Equal(100, store.Current.Battery.Right?.Value.Level);
            Assert.Contains(DeviceToggle.GamingMode, Assert.IsType<EdifierProfile>(store.Current.Profile).Toggles);
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation), Ct)).IsSuccess);
            Assert.Contains(device.Written, w => w.SequenceEqual(Hex("AA EC C1 00 02 1B 01 75")));
            Assert.True((await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).IsSuccess);
        });
    }

    [Fact]
    public async Task FitClipUltra_NeverSendsNoiseControl()
    {
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { State = Hex("03 50 4B 00 03") };
        await RunAsync("EDIFIER FitClip Ultra", device, false, async (controller, store) =>
        {
            Assert.Equal(80, store.Current.Battery.Left?.Value.Level);
            Assert.Contains(DeviceToggle.GamingMode, Assert.IsType<EdifierProfile>(store.Current.Profile).Toggles);
            Assert.Empty(store.Current.Profile!.NoiseControlOptions);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation), Ct)).Status);
            Assert.Equal(CommandStatus.Success, (await controller.RefreshAsync(Ct)).Status);
            Assert.DoesNotContain(device.Requests, r => r.Command is 0xCC or 0xC1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task X5Pro_KeepsSettingsWithoutReplySamplesExperimental(bool allowExperimental)
    {
        var device = new FakeEdifier(Hex("17 03"), version2: true, xor: true) { State = Hex("03 5A 55 46 01") };
        await RunAsync("EDIFIER X5 Pro", device, allowExperimental, async (controller, store) =>
        {
            Assert.Equal(70, store.Current.Battery.Case?.Value.Level);
            Assert.Equal(new NoiseControlState(NoiseControlMode.Off), store.Current.NoiseControl?.Value);
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.True(profile.Confirmed.HasFlag(EdifierFeatures.InEarSwitch));
            Assert.Equal(CapabilitySupport.Experimental, profile.Capabilities.Get(DeviceCapability.InEarDetection).Support);
            var result = await controller.SetToggleAsync(DeviceToggle.InEarDetection, false, Ct);
            if (allowExperimental)
            {
                Assert.Equal([DeviceToggle.GamingMode, DeviceToggle.InEarDetection], profile.Toggles);
                Assert.True(result.IsSuccess);
                Assert.Equal(Hex("00"), device.Last(0xFC));
            }
            else
            {
                Assert.Empty(profile.Toggles);
                Assert.Equal(CommandStatus.Unsupported, result.Status);
                Assert.DoesNotContain(device.Requests, r => r.Command == 0xFC);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task V1HeadsetOnBesFraming_FallsBackToBatteryOnly(bool xor)
    {
        // Matched as a W820NB variant but ignoring every v1 frame, like the W820NB 三金标版 diagnostics.
        var device = new FakeEdifier(Hex("02 06"), version2: true, xor: xor) { Battery = [70] };
        await RunAsync("EDIFIER W820NB三金标版", device, true, async (controller, store) =>
        {
            Assert.Equal(70, store.Current.Battery.Left?.Value.Level);
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal("edifier-w820nb", profile.ModelId);
            Assert.Empty(profile.NoiseControlOptions);
            Assert.Empty(profile.Toggles);
            Assert.Null(store.Current.NoiseControl);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation), Ct)).Status);
            Assert.Equal(CommandStatus.Unsupported, (await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct)).Status);
            Assert.Equal(CommandStatus.Success, (await controller.RefreshAsync(Ct)).Status);
            // Over v2 only the read-only battery query is ever sent.
            Assert.All(device.Requests, r => Assert.Equal(0xD0, r.Command));
        });
    }

    [Fact]
    public async Task RawTrace_LogsKnownPayloadsButOnlyTheLengthOfOthers()
    {
        var device = new FakeEdifier(Hex("02 06"));
        var trace = new RecordingTrace();
        var identity = Device("EDIFIER W820NB");
        var profile = (IControllableProfile)new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(identity)!;
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile });
        var context = new ControllerContext(identity, store, () => false, NullLoggerFactory.Instance, TimeProvider.System, trace);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var emulator = Task.Run(() => device.RunAsync(stop.Token), Ct);
        await using var controller = profile.CreateController(device.Channel, context);
        try
        {
            Assert.True(await controller.InitializeAsync(Ct));
            // An unsolicited frame with a command outside the known set (e.g. a name) and stray bytes.
            device.Channel.Receive(EdifierFrameCodec.Encode(EdifierConstants.ResponseHeadBb, 0xC9, "Secret"u8));
            device.Channel.Receive([0x01, 0x02, 0x03, 0x04]);
            await Task.Delay(100, Ct);
            Assert.Contains("TX EDIFIER v1 D0 ", trace.Lines);
            Assert.Contains("RX EDIFIER v1 D0 50", trace.Lines);
            Assert.Contains("RX EDIFIER v1 CC 0206", trace.Lines);
            Assert.Contains("RX EDIFIER v1 C9 <6 bytes> unsolicited", trace.Lines);
            Assert.Contains("RX EDIFIER no complete frame in 4 bytes, head 010203", trace.Lines);
            Assert.DoesNotContain(trace.Lines, l => l.Contains("536563726574", StringComparison.Ordinal));
        }
        finally
        {
            await stop.CancelAsync();
            await emulator;
        }
    }

    [Fact]
    public async Task W830nb_RawTraceShowsShortUnsolicitedFramesInPlaintextWithoutReacting()
    {
        // Issue #18: a noise change pushed in a command nobody recorded must be visible in the trace,
        // XOR removed, while an address-sized payload still shows only its length.
        var device = new FakeEdifier(Hex("1B 06"), version2: true, xor: true) { Battery = [55] };
        var trace = new RecordingTrace();
        var identity = Device("EDIFIER W830NB");
        var profile = (IControllableProfile)new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(identity)!;
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile });
        var context = new ControllerContext(identity, store, () => false, NullLoggerFactory.Instance, TimeProvider.System, trace);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var emulator = Task.Run(() => device.RunAsync(stop.Token), Ct);
        await using var controller = (EdifierDeviceController)profile.CreateController(device.Channel, context);
        try
        {
            Assert.True(await controller.InitializeAsync(Ct));
            await controller.DeferredSettingsRead.WaitAsync(Ct);
            var noise = store.Current.NoiseControl;
            int written = device.Written.Count;
            device.Channel.Receive(EdifierFrameCodec.EncodeV2(0x3A, [0x02], EdifierConstants.ResponseHeadBb, xor: true));
            device.Channel.Receive(EdifierFrameCodec.EncodeV2(0xC8, [0x11, 0x22, 0x33, 0x44, 0x55, 0x66], EdifierConstants.ResponseHeadBb, xor: true));
            await Task.Delay(100, Ct);
            Assert.Contains("TX EDIFIER v2 D0 ", trace.Lines);
            Assert.Contains("RX EDIFIER v2 D0 37", trace.Lines);
            Assert.Contains("RX EDIFIER v2 3A 02 unsolicited", trace.Lines);
            Assert.Contains("RX EDIFIER v2 C8 <6 bytes> unsolicited", trace.Lines);
            Assert.DoesNotContain(trace.Lines, l => l.Contains("112233", StringComparison.Ordinal));
            Assert.Equal(noise, store.Current.NoiseControl);
            Assert.Equal(written, device.Written.Count);
        }
        finally
        {
            await stop.CancelAsync();
            await emulator;
        }
    }

    private sealed class RecordingTrace : EncoDeck.Protocol.Oppo.IProtocolTrace
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get { lock (_lines) return [.. _lines]; }
        }

        public void OnFrame(EncoDeck.Protocol.Oppo.FrameDirection direction, EncoDeck.Protocol.Oppo.OppoFrame frame, DateTimeOffset timestamp)
        {
        }

        public void OnRawReceived(ReadOnlySpan<byte> data, DateTimeOffset timestamp)
        {
        }

        public void OnBrandFrame(EncoDeck.Protocol.Oppo.FrameDirection direction, string summary, DateTimeOffset timestamp)
        {
            lock (_lines) _lines.Add($"{(direction == EncoDeck.Protocol.Oppo.FrameDirection.Sent ? "TX" : "RX")} {summary}");
        }
    }

    [Fact]
    public async Task W820nb_SilentGameModeAndTimerDoNotHoldBackBatteryOrNoise()
    {
        // A variant that never answers game mode (0x08) or the timer (0xD3): the session is ready with
        // battery and noise control first; the two settings stay hidden once their reads time out.
        var device = new FakeEdifier(Hex("02 06")) { Silent = [0x08, 0xD3] };
        var identity = Device("EDIFIER W820NB");
        var profile = (IControllableProfile)new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(identity)!;
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile });
        var context = new ControllerContext(identity, store, () => false, NullLoggerFactory.Instance, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var emulator = Task.Run(() => device.RunAsync(stop.Token), Ct);
        await using var controller = (EdifierDeviceController)profile.CreateController(device.Channel, context);
        try
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            Assert.True(await controller.InitializeAsync(Ct));
            Assert.True(started.Elapsed < EdifierDeviceController.RequestTimeout, $"Session took {started.Elapsed}.");
            Assert.NotNull(store.Current.Battery);
            Assert.NotNull(store.Current.NoiseControl);

            await controller.DeferredSettingsRead.WaitAsync(Ct);
            Assert.Null(Timer(store));
            Assert.False(store.Current.Toggles.ContainsKey(DeviceToggle.GamingMode));
            Assert.DoesNotContain(DeviceToggle.GamingMode, ((IControllableProfile)store.Current.Profile!).Toggles);
        }
        finally
        {
            await stop.CancelAsync();
            await emulator;
        }
    }

    /// <summary>The power-off timer the headset reported, in minutes (a shared device option).</summary>
    private static int? Timer(DeviceStateStore store) =>
        store.Current.Options.TryGetValue(EdifierDeviceController.PowerOffOption, out var option) ? option.Value.Value : null;

    [Fact]
    public void PowerOffTimer_IsOfferedAsADeviceOption()
    {
        var option = EdifierDeviceController.PowerOffTimerOption(60);
        Assert.Equal(new[] { 0, 5, 15, 30, 60, 180 }, option.Choices.Select(c => c.Value));
        Assert.Equal(("PowerOff_Hours", "1"), (option.Choices[4].LabelKey, option.Choices[4].Argument));
        Assert.True(option.Accepts(180));
        // A reported value outside the official list is shown as reported.
        Assert.Contains(EdifierDeviceController.PowerOffTimerOption(45).Choices, c => c.Value == 45 && c.LabelKey == "PowerOff_Minutes");
    }

    [Fact]
    public async Task LolliPro5_ReadsAndWritesEverySupportedSetting()
    {
        var device = new FakeEdifier(Hex("2E 05 06"), true)
        {
            Lolli = true,
            State = [3, 0x51, 0x51, 0, 3, 0x11],
            SoundEffect = 2,
            Scene = [0, 6],
        };
        await RunAsync("EDIFIER Lolli Pro 5", device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal("edifier-479", profile.ModelId);
            Assert.Equal(81, store.Current.Battery.Left?.Value.Level);
            Assert.Equal(81, store.Current.Battery.Right?.Value.Level);
            Assert.Equal(NoiseControlMode.Transparency, store.Current.NoiseControl?.Value.Mode);
            Assert.Equal("ambient0", store.Current.NoiseControl?.Value.LevelId);
            // Four fixed presets; slot 4 ("发烧友" / audiophile) is the custom curve itself.
            Assert.Equal(4, profile.EqualizerPresets.Count);
            Assert.Equal("edifier-eq-2", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(6, profile.GestureSlots.Count);
            Assert.Equal(6, store.Current.KeyFunctions?.Value.Count);
            Assert.Equal(5, store.Current.PromptVolume?.Value);
            Assert.Contains(profile.NoiseControlOptions, o => o.LevelId == EdifierSettings.AdaptiveLevel);
            Assert.Equal(0, store.Current.Options[EdifierSettings.SceneOption].Value.Value);
            Assert.Equal(0, store.Current.Options[EdifierDeviceController.PowerOffOption].Value.Value);
            Assert.Equal([0, 10, 20, 30, 60, 90],
                store.Current.Options[EdifierDeviceController.PowerOffOption].Value.Choices.Select(c => c.Value).ToArray());
            Assert.Equal(2, store.Current.Options[EdifierSettings.HdCodecOption].Value.Value);
            Assert.Equal(7, store.Current.Options[EdifierSettings.SensitivityOption].Value.Value);
            Assert.Equal(2, store.Current.Options[EdifierSettings.WearModeOption].Value.Value);

            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.NoiseCancellation, EdifierSettings.AdaptiveLevel), Ct)).IsSuccess);
            Assert.Equal("2E01", Convert.ToHexString(device.Last(0xC1)));
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(3)), Ct)).IsSuccess);
            Assert.Equal("2E0509", Convert.ToHexString(device.Last(0xC1)));
            Assert.False((await controller.SetEqualizerPresetAsync("edifier-eq-4", Ct)).IsSuccess);
            Assert.True((await ((IAdvancedDeviceCommands)controller).SelectCustomEqualizerAsync(
                Assert.Single(store.Current.CustomEqualizers!.Value).Id, Ct)).IsSuccess);
            Assert.Equal("04", Convert.ToHexString(device.Last(0xC4)));
            Assert.Null(store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(4, store.Current.Equalizer?.Value.RawPresetValue);
            Assert.True(Assert.Single(store.Current.CustomEqualizers!.Value).IsSelected);
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SceneOption, 1, Ct)).IsSuccess);
            Assert.Equal("01", Convert.ToHexString(device.Last(0x09)));
            Assert.True((await controller.SetOptionAsync(EdifierDeviceController.PowerOffOption, 10, Ct)).IsSuccess);
            Assert.Equal("000A", Convert.ToHexString(device.Last(0xD1)));
            Assert.True((await controller.SetPromptVolumeAsync(8, Ct)).IsSuccess);
            Assert.Equal("08", Convert.ToHexString(device.Last(0x06)));
            var firstSlot = profile.GestureSlots[0];
            Assert.True((await ((IAdvancedDeviceCommands)controller).SetKeyFunctionAsync(
                new KeyFunction(firstSlot.Side, firstSlot.Button, firstSlot.Action, 3), Ct)).IsSuccess);
            Assert.Equal("0103", Convert.ToHexString(device.Last(0xF1)));
            Assert.True((await controller.SetOptionAsync(EdifierSettings.SensitivityOption, 9, Ct)).IsSuccess);
            Assert.Equal("0209", Convert.ToHexString(device.Last(0xFE)));
            Assert.True((await controller.SetOptionAsync(EdifierSettings.WearModeOption, 1, Ct)).IsSuccess);
            Assert.Equal("0101", Convert.ToHexString(device.Last(0xFC)));
            Assert.True((await controller.SetOptionAsync(EdifierSettings.HdCodecOption, 4, Ct)).IsSuccess);
            Assert.Equal("0C04", Convert.ToHexString(device.Last(0x92)));
            Assert.True(store.Current.LinkRestarting);
            Assert.Empty(device.Last(0x43));
            Assert.Equal(EdifierProfile.LolliPro5BandEqualizer, Assert.IsType<EdifierProfile>(store.Current.Profile).BandEqualizer);
            Assert.Equal(8, Assert.Single(store.Current.CustomEqualizers!.Value).Bands[0].Gain);
        });
    }

    [Fact]
    public async Task LolliPro5_ReadsAndWritesCustomEqCurve()
    {
        var device = new FakeEdifier(Hex("2E 05 06"), true) { Lolli = true, State = [3, 0x51, 0x51, 0, 3, 0x11] };
        await RunAsync("EDIFIER Lolli Pro 5", device, false, async (controller, store) =>
        {
            var profile = Assert.IsType<EdifierProfile>(store.Current.Profile);
            Assert.Equal(EdifierProfile.LolliPro5BandEqualizer, profile.BandEqualizer);
            Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.CustomEqualizer, false));
            var curve = Assert.IsType<CustomEqualizer>(Assert.Single(store.Current.CustomEqualizers!.Value));
            Assert.Equal(
            [
                new EqualizerBand(60, 8, 10), new EqualizerBand(1000, 7, 12),
                new EqualizerBand(4000, 10, 18), new EqualizerBand(6000, 8, 10),
            ], curve.Bands);
            Assert.Equal(0, curve.MinGain);
            Assert.Equal(12, curve.MaxGain);
            Assert.Equal(6, Assert.IsType<EdifierProfile>(store.Current.Profile).BandEqualizer!.GainOffset);
            Assert.Equal("@Edifier_Lolli_Eq_Audiophile", curve.Name);
            Assert.False(curve.IsSelected);

            var updated = curve with
            {
                Bands =
                [
                    new EqualizerBand(20, 5, 12), new EqualizerBand(300, 7, 12),
                    new EqualizerBand(4000, 10, 18), new EqualizerBand(6000, 8, 10),
                ],
            };
            Assert.True((await ((IAdvancedDeviceCommands)controller).SaveCustomEqualizerAsync(updated, Ct)).IsSuccess);
            // Editing the curve activates EQ slot 4 (audiophile) before writing its bands.
            Assert.Equal("04", Convert.ToHexString(device.Last(0xC4)));
            Assert.Null(store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(4, store.Current.Equalizer?.Value.RawPresetValue);
            // Write frames carry 0x00 in byte 1; the headset reports 0x02 in its 0x43 read-back.
            Assert.Equal(
            [
                "00000014050C", "0100012C070C", "02000FA00A12", "03001770080A",
            ], device.Requests.Where(r => r.Command == 0x44).Select(r => Convert.ToHexString(r.Payload)).ToArray());
            Assert.Equal(updated.Bands, Assert.Single(store.Current.CustomEqualizers!.Value).Bands);
            Assert.True(Assert.Single(store.Current.CustomEqualizers!.Value).IsSelected);

            // A preset read-back clears the curve selection so the preset radio button lights up.
            Assert.True((await controller.SetEqualizerPresetAsync("edifier-eq-1", Ct)).IsSuccess);
            Assert.Equal("edifier-eq-1", store.Current.Equalizer?.Value.ActivePresetId);
            Assert.False(Assert.Single(store.Current.CustomEqualizers!.Value).IsSelected);

            // Selecting the curve switches back to audiophile slot 4, rewrites its bands and lights up the radio button.
            Assert.True((await ((IAdvancedDeviceCommands)controller).SelectCustomEqualizerAsync(curve.Id, Ct)).IsSuccess);
            Assert.Equal("04", Convert.ToHexString(device.Last(0xC4)));
            Assert.Null(store.Current.Equalizer?.Value.ActivePresetId);
            Assert.Equal(4, store.Current.Equalizer?.Value.RawPresetValue);
            Assert.True(Assert.Single(store.Current.CustomEqualizers!.Value).IsSelected);
            Assert.Equal(updated.Bands, Assert.Single(store.Current.CustomEqualizers!.Value).Bands);

            // Out-of-range frequency, gain or Q is rejected without sending any band write.
            int before = device.Requests.Count(r => r.Command == 0x44);
            Assert.False((await ((IAdvancedDeviceCommands)controller).SaveCustomEqualizerAsync(
                updated with { Bands = [new EqualizerBand(201, 5, 12), .. updated.Bands.Skip(1)] }, Ct)).IsSuccess);
            Assert.False((await ((IAdvancedDeviceCommands)controller).SaveCustomEqualizerAsync(
                updated with { Bands = [new EqualizerBand(20, 13, 12), .. updated.Bands.Skip(1)] }, Ct)).IsSuccess);
            Assert.False((await ((IAdvancedDeviceCommands)controller).SaveCustomEqualizerAsync(
                updated with { Bands = [new EqualizerBand(20, 5, 21), .. updated.Bands.Skip(1)] }, Ct)).IsSuccess);
            Assert.Equal(before, device.Requests.Count(r => r.Command == 0x44));
        });
    }

    [Fact]
    public async Task LolliPro5_EntersAmbientWithTwoByteModeWrite_ThenSetsGain()
    {
        var device = new FakeEdifier(Hex("2E 01"), true) { Lolli = true, State = [3, 0x51, 0x51, 0, 3, 0x11] };
        await RunAsync("EDIFIER Lolli Pro 5", device, false, async (controller, store) =>
        {
            // Top-level transparency button (no level): [2E 05] enters ambient with its last gain.
            Assert.True((await controller.SetNoiseControlAsync(new(NoiseControlMode.Transparency), Ct)).IsSuccess);
            Assert.Equal("2E05", Convert.ToHexString(device.Last(0xC1)));
            Assert.Equal(NoiseControlMode.Transparency, store.Current.NoiseControl?.Value.Mode);
            Assert.Equal("ambient0", store.Current.NoiseControl?.Value.LevelId);

            Assert.True((await controller.SetNoiseControlAsync(
                new(NoiseControlMode.NoiseCancellation, EdifierSettings.AdaptiveLevel), Ct)).IsSuccess);
            Assert.Equal("2E01", Convert.ToHexString(device.Last(0xC1)));

            // Choosing a specific ambient level from ANC: [2E 05] first, then [2E 05 gain].
            int before = device.Requests.Count(r => r.Command == 0xC1);
            Assert.True((await controller.SetNoiseControlAsync(
                new(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(3)), Ct)).IsSuccess);
            var writes = device.Requests.Where(r => r.Command == 0xC1).Skip(before).Select(r => Convert.ToHexString(r.Payload)).ToArray();
            Assert.Equal(["2E05", "2E0509"], writes);
            Assert.Equal("ambient+3", store.Current.NoiseControl?.Value.LevelId);

            // Already in ambient: one 3-byte gain write, no mode entry.
            before = device.Requests.Count(r => r.Command == 0xC1);
            Assert.True((await controller.SetNoiseControlAsync(
                new(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(-2)), Ct)).IsSuccess);
            Assert.Equal(["2E0504"], device.Requests.Where(r => r.Command == 0xC1).Skip(before).Select(r => Convert.ToHexString(r.Payload)).ToArray());
        });
    }

    [Theory]
    [InlineData("EDIFIER Lolli ANC")]
    [InlineData("EDIFIER Lolli Air")]
    [InlineData("EDIFIER Lolli Pro SE")]
    [InlineData("EDIFIER Lolli5 ANC")]
    [InlineData("EDIFIER Atom Lace")]
    [InlineData("EDIFIER Atom ANC")]
    public void LolliPro5Family_StaysExperimentalUntilOptIn(string name)
    {
        var profile = Match(name);
        var spec = profile.Spec;
        Assert.Equal(EdifierFraming.V2, spec.Framing);
        Assert.Equal(EdifierAnc.SlotLolliPro5, spec.Anc);
        Assert.Equal(spec.Features, spec.Experimental);
        Assert.Contains("Only tested on Edifier Lolli Pro 5", spec.Evidence);

        var gated = profile.WithConfirmed(spec.Features, false);
        var optedIn = profile.WithConfirmed(spec.Features, true);
        Assert.Equal(CapabilitySupport.Experimental, gated.Capabilities.Get(DeviceCapability.Equalizer).Support);
        Assert.Equal(CapabilitySupport.Experimental, gated.Capabilities.Get(DeviceCapability.CustomEqualizer).Support);
        foreach (EdifierFeatures feature in Enum.GetValues<EdifierFeatures>())
        {
            if (feature == EdifierFeatures.None || !spec.Features.HasFlag(feature)) continue;
            Assert.False(gated.Offers(feature));
            Assert.True(optedIn.Offers(feature));
        }
    }

    private static async Task RunAsync(string name, FakeEdifier device, bool allowExperimental,
        Func<IDeviceController, DeviceStateStore, Task> assertions, EdifierPrompts? prompts = null)
    {
        var identity = Device(name);
        var profile = (IControllableProfile)new DeviceProfileRegistry(EdifierProfiles.CreateBuiltIn()).Match(identity)!;
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile });
        var context = new ControllerContext(identity, store, () => allowExperimental, NullLoggerFactory.Instance, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var emulator = Task.Run(() => device.RunAsync(stop.Token), Ct);
        await using var controller = profile.CreateController(device.Channel, context);
        if (prompts is not null) ((EdifierDeviceController)controller).Prompts = prompts;
        try
        {
            Assert.True(await controller.InitializeAsync(Ct));
            // Game mode and the power-off timer are read in the background after the session is ready.
            if (controller is EdifierDeviceController edifier) await edifier.DeferredSettingsRead.WaitAsync(Ct);
            await assertions(controller, store);
        }
        finally
        {
            await stop.CancelAsync();
            await emulator;
        }
    }

    /// <summary>
    /// An EDIFIER headset that answers like the captured sessions: queries report the current value,
    /// writes are echoed (or acknowledged with a <c>CC</c> head) and applied unless told to ignore them.
    /// </summary>
    private sealed class FakeEdifier(byte[] noise, bool version2 = false, bool xor = false)
    {
        private readonly List<(byte Command, byte[] Payload)> _requests = [];
        private byte[] _noise = noise;
        private byte _lolliGain = 6;
        private byte[]? _timer;
        private byte _game, _inEar = 1;
        private byte[] _hd = [0x0C, 0x02];
        private byte[] _sens = [0x02, 0x07];
        private byte[] _wear = [0x01, 0x02];
        private byte _tone = 5;
        private byte[]? _lolliTimer;
        // Captured Lolli Pro 5 0x43 curve: 60/1000/4000/6000 Hz, "人声".
        private byte[] _customEq = Hex("0B 04 00 02 00 3C 08 0A 01 02 03 E8 07 0C 02 02 0F A0 0A 12 03 02 17 70 08 0A 0F 8D 0E 6B E4 BA BA E5 A3 B0");
        private readonly Dictionary<int, byte[]> _taps = new()
        {
            [1] = [1, 2, 0], [2] = [2, 2, 0], [3] = [3, 1, 0],
            [4] = [4, 1, 0], [8] = [8, 5, 0x13], [9] = [9, 6, 0],
        };

        public FakeByteChannel Channel { get; } = new();

        public bool IgnoreWrites { get; init; }

        /// <summary>Commands this variant never answers.</summary>
        public byte[] Silent { get; init; } = [];

        public byte[] Battery { get; init; } = [80];

        public byte[] State { get; init; } = [3, 80, 70, 60];

        /// <summary>Lolli Pro 5 plaintext BES v2 layout for the more complete setting set.</summary>
        public bool Lolli { get; init; }

        public byte KeyMask { get; set; } = 7;

        public byte SoundEffect { get; set; }

        /// <summary>W830NB-style <c>0x08</c> report <c>[scene][extra]</c>; null answers a game Boolean.</summary>
        public byte[]? Scene { get; set; }

        /// <summary>
        /// After a scene, sound effect or noise mode change the headset announces it and ignores those writes for
        /// this long (issue #18); ambient level steps are not announced.
        /// </summary>
        public TimeSpan Prompt { get; init; }

        /// <summary>Scene writes to ignore before the headset answers again (a prompt this test does not model).</summary>
        public int IgnoreSceneWrites { get; set; }

        /// <summary>A scene the headset refuses with a <c>16 08</c> notice instead of the echo (spatial through BlueCaster, issue #18).</summary>
        public int? RefusedScene { get; init; }

        private DateTime _busyUntil;

        /// <summary>Prompted writes lost because the headset was announcing the previous change.</summary>
        public int LostWrites { get; private set; }

        /// <summary>The headset's button changes the scene: it reports the new one unsolicited and announces it.</summary>
        public void PressSceneButton(int scene)
        {
            Scene = [(byte)scene, 6];
            _busyUntil = DateTime.UtcNow + Prompt;
            Channel.Receive(Encode(EdifierConstants.ResponseHeadBb, 0x08, Scene));
        }

        /// <summary>The headset's button changes the noise mode (W830NB slot): reported unsolicited and announced.</summary>
        public void PressNoiseButton(byte mode)
        {
            _noise = [0x1B, mode];
            _busyUntil = DateTime.UtcNow + Prompt;
            Channel.Receive(Encode(EdifierConstants.ResponseHeadBb, 0xCC, _noise));
        }

        /// <summary>Whether a write is announced with a prompt: a new scene, sound effect or noise mode.</summary>
        private bool Announces(byte command, byte[] p) => command switch
        {
            0x09 => Scene is not null && p.Length > 0 && p[0] != Scene[0],
            0xC4 => p.Length > 0 && p[0] != SoundEffect,
            0xC1 => version2 && p.Length > 1 && (_noise.Length < 2 || p[1] != _noise[1]),
            _ => false,
        };

        public IReadOnlyList<(byte Command, byte[] Payload)> Requests
        {
            get { lock (_requests) return [.. _requests]; }
        }

        public IReadOnlyList<byte[]> Written => Channel.Written;

        public byte[] Last(byte command) => Requests.Last(r => r.Command == command).Payload;

        public async Task RunAsync(CancellationToken ct)
        {
            int handled = 0;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var writes = Channel.Written;
                    for (; handled < writes.Count; handled++)
                    {
                        // A request in the other framing goes unanswered, as on the headset.
                        if (Parse(writes[handled]) is not (var command, var payload)) continue;
                        lock (_requests) _requests.Add((command, payload));
                        if (command is 0x09 or 0xC4 or 0xC1 && DateTime.UtcNow < _busyUntil)
                        {
                            LostWrites++;
                            continue;  // announcing the last change: the write is lost
                        }
                        if (command == 0x09 && Scene is not null && payload is [var scene, ..])
                        {
                            if (IgnoreSceneWrites > 0)
                            {
                                IgnoreSceneWrites--;
                                continue;  // a prompt this test does not model
                            }
                            if (RefusedScene == scene)
                            {
                                Channel.Receive(Encode(EdifierConstants.ResponseHeadBb, EdifierConstants.StateNotice, [0x08]));
                                continue;
                            }
                        }
                        if (!IgnoreWrites && Announces(command, payload)) _busyUntil = DateTime.UtcNow + Prompt;
                        if (!Silent.Contains(command) && Answer(command, payload) is { } reply) Channel.Receive(Encode(reply.Head, command, reply.Payload));
                    }
                    await Task.Delay(5, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        }

        private (byte Command, byte[] Payload)? Parse(byte[] request)
        {
            bool isVersion2 = request[1] == EdifierConstants.AppCode;
            if (isVersion2 != version2) return null;
            if (!version2) return (request[2], request[3..^2]);
            byte[] payload = request[5..^1];
            if (xor) EdifierFrameCodec.Xor(payload);
            return (request[2], payload);
        }

        private byte[] Encode(byte head, byte command, byte[] payload)
        {
            if (!version2) return EdifierFrameCodec.Encode(head, command, payload);
            byte[] sent = [.. payload];
            if (xor) EdifierFrameCodec.Xor(sent);
            return EdifierFrameCodec.EncodeV2(command, sent, head);
        }

        private (byte Head, byte[] Payload)? Answer(byte command, byte[] p)
        {
            const byte bb = EdifierConstants.ResponseHeadBb, cc = EdifierConstants.ResponseHeadCc;
            if (Lolli)
            {
                switch (command)
                {
                    case 0xF2: return (bb, State);
                    case 0xCC: return (bb, _noise);
                    case 0xC1:
                        if (!IgnoreWrites)
                        {
                            // Lolli Pro 5: [2E 05] enters ambient with the last gain; the 3-byte gain form
                            // is ignored unless the headset is already in ambient (phone app verified).
                            bool inAmbient = _noise.Length >= 2 && _noise[1] == EdifierConstants.LolliAmbient;
                            if (p is [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient])
                                _noise = [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient, _lolliGain];
                            else if (p is [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient, var gain])
                            {
                                if (inAmbient) { _lolliGain = gain; _noise = p; }
                            }
                            else _noise = p;
                        }
                        return (bb, p is [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient]
                            ? _noise : p);
                    case 0xD5: return (bb, [SoundEffect]);
                    case 0xC4: if (!IgnoreWrites) SoundEffect = p[0]; return (bb, p);
                    case 0x08: return (bb, Scene ?? [0, 6]);
                    case 0x09: if (!IgnoreWrites) Scene = [p[0], 6]; return (bb, p);
                    case 0xF0: return p is [var trig, ..] && _taps.TryGetValue(trig, out var tap) ? (bb, tap) : null;
                    case 0xF1: if (!IgnoreWrites && p.Length >= 2) _taps[p[0]] = [.. p]; return (bb, p);
                    case 0x91: return (bb, _hd);
                    case 0x92: if (!IgnoreWrites) _hd = p; return (bb, p);
                    case 0xFD: return (bb, _sens);
                    case 0xFE: if (!IgnoreWrites) _sens = p; return (bb, p);
                    case 0x05: return (bb, [_tone]);
                    case 0x06: if (!IgnoreWrites) _tone = p[0]; return (bb, p);
                    case 0xD3: return (bb, _lolliTimer ?? [0, 0]);
                    case 0xD1: if (!IgnoreWrites) _lolliTimer = p; return (cc, [1]);
                    case 0xD2: if (!IgnoreWrites) _lolliTimer = null; return (cc, [1]);
                    case 0xFB: return (bb, _wear);
                    case 0xFC: if (!IgnoreWrites) _wear = p; return (bb, p);
                    case 0x43: return (bb, _customEq);
                    case 0x44:
                        if (!IgnoreWrites && p.Length == 6 && p[0] < 4)
                        {
                            Array.Copy(p, 2, _customEq, 2 + 6 * p[0] + 2, 4);
                        }
                        return (bb, [1]);
                    default: return null;
                }
            }
            switch (command)
            {
                case 0xD8: return (bb, new byte[21]); // Synthetic: preserve length, not device-specific contents.
                case 0xD0: return (bb, Battery);
                case 0xF2: return (bb, State);
                case 0xCC: return (bb, _noise);
                case 0xC1:
                    if (!IgnoreWrites) _noise = version2 ? p : p.Length == 2 ? p : [p[0], _noise.Length > 1 ? _noise[1] : (byte)6];
                    return (bb, p);
                case 0x08: return (bb, Scene ?? [_game]);
                case 0x09:
                    if (!IgnoreWrites)
                    {
                        if (Scene is not null) Scene = p;
                        else _game = p[0];
                    }
                    return (bb, p);
                case 0xFB: return (bb, [_inEar]);
                case 0xFC:
                    if (!IgnoreWrites) _inEar = p[0];
                    return (bb, p);
                case 0xF0: return (bb, [0x0A, KeyMask]);
                case 0xF1:
                    if (!IgnoreWrites) KeyMask = p[1];
                    return (bb, p);
                case 0xD5: return (bb, [SoundEffect]);
                case 0xC4:
                    if (!IgnoreWrites) SoundEffect = p[0];
                    return (cc, p);
                case 0xD3: return (bb, _timer ?? [0]);
                case 0xD1:
                    if (!IgnoreWrites) _timer = p;
                    return (cc, [1]);
                case 0xD2:
                    if (!IgnoreWrites) _timer = null;
                    return (cc, [1]);
                default: return null;
            }
        }
    }
}
