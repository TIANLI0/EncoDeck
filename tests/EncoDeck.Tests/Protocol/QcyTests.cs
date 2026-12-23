// SPDX-License-Identifier: GPL-3.0-only
using System.Threading.Channels;
using System.Xml.Linq;
using EncoDeck.Bluetooth.Gatt;
using EncoDeck.Bluetooth.Rfcomm;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.Resources;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Brands;
using EncoDeck.Protocol.Brands.Qcy;
using EncoDeck.Protocol.Transport;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Tests.Protocol;

public class QcyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] RealState = Convert.FromHexString(
        "FF1F10010208030E0E100901021404FFFF00001F0205001D020A102301022D0100");

    private static (QcyDeviceController Controller, DeviceStateStore Store) Create(
        FakeQcyDevice device, string name = "QCY Crossky C50S", TimeProvider? time = null)
    {
        var identity = new DeviceIdentity("dev-qcy", name, new BluetoothAddress(0x1001));
        var profile = BuiltInProfiles.Create().OfType<QcyCrosskyC50sProfile>().Single();
        var store = new DeviceStateStore();
        store.Reset(DeviceState.Empty with { Device = identity, Profile = profile, Connection = DeviceConnectionState.ControlConnecting });
        var context = new ControllerContext(identity, store, () => false, NullLoggerFactory.Instance, time ?? TimeProvider.System);
        return ((QcyDeviceController)profile.CreateController(device, context), store);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(20, Ct);
        Assert.True(condition());
    }

    private static int StateReadCount(FakeQcyDevice device) =>
        device.Received.Count(r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0);

    private static async Task<CommandResult> CompleteWithVirtualTimeAsync(Task<CommandResult> command, QcyTimeProvider time)
    {
        for (int i = 0; i < 16 && !command.IsCompleted; i++)
        {
            await WaitUntilAsync(() => command.IsCompleted || time.HasTimerDueWithin(TimeSpan.FromMilliseconds(150)));
            if (command.IsCompleted) break;
            time.Advance(TimeSpan.FromMilliseconds(150));
        }
        return await command.WaitAsync(TimeSpan.FromSeconds(5), Ct);
    }

    [Theory]
    [InlineData("QCY Crossky C50S")]
    [InlineData("qcy crossky c50s")]
    [InlineData("QCY-Crossky_C50S")]
    [InlineData("qcycrosskyc50s")]
    [InlineData("ＱＣＹ　Ｃｒｏｓｓｋｙ　Ｃ５０Ｓ")]
    [InlineData("ｑｃｙ　ｃｒｏｓｓｋｙ　ｃ５０ｓ")]
    public void Profile_MatchesTheExactVerifiedName(string name)
    {
        var profile = BuiltInProfiles.Create().OfType<QcyCrosskyC50sProfile>().Single();
        Assert.Equal(100, profile.MatchScore(new DeviceIdentity("d", name, new BluetoothAddress(0x1001))));
    }

    [Theory]
    [InlineData("Crossky C50S")]
    [InlineData("C50S")]
    [InlineData("QCY Crossky C50")]
    [InlineData("C50S Pro")]
    [InlineData("C50S-APP")]
    [InlineData("QCY Crossky C50S Pro")]
    [InlineData("QCY Crossky C50S-APP")]
    [InlineData("QCY ArcBuds Lite")]
    [InlineData("")]
    public void Profile_RejectsOtherModels(string name)
    {
        var profile = BuiltInProfiles.Create().OfType<QcyCrosskyC50sProfile>().Single();
        Assert.Equal(0, profile.MatchScore(new DeviceIdentity("d", name, new BluetoothAddress(0x1001))));
    }

    [Theory]
    [InlineData("Ｃｒｏｓｓｋｙ　Ｃ５０Ｓ")]
    [InlineData("ＱＣＹ　ＡｒｃＢｕｄｓ　Ｌｉｔｅ")]
    [InlineData("ＱＣＹ　Ｃｒｏｓｓｋｙ　Ｃ５０")]
    [InlineData("Ｃ５０Ｓ　Ｐｒｏ")]
    [InlineData("Ｃ５０Ｓ－ＡＰＰ")]
    public void Profile_RejectsOtherModelsInFullWidth(string name)
    {
        var profile = BuiltInProfiles.Create().OfType<QcyCrosskyC50sProfile>().Single();
        Assert.Equal(0, profile.MatchScore(new DeviceIdentity("d", name, new BluetoothAddress(0x1001))));
    }

    [Fact]
    public void ResourceKey_QcyUsesCacheIdentityOnlyWithoutDownload()
    {
        foreach (uint? productId in new uint?[] { null, 0x123456 })
        {
            var key = new DeviceResourceKey("qcy-crossky-c50s", productId, 1, "QCY Crossky C50S", "QCY Crossky C50S");
            Assert.False(key.UsesOplusId);
            Assert.False(key.CanDownload);
            Assert.StartsWith("qcy-", key.CacheIdentity, StringComparison.Ordinal);
            Assert.True(key.CacheIdentity.Length > "qcy-".Length);
        }
    }

    [Fact]
    public void Profile_IsRegisteredAndDescribesTheVerifiedTransport()
    {
        var registry = new DeviceProfileRegistry(BuiltInProfiles.Create());
        var matched = registry.Match(new DeviceIdentity("dev-qcy", "QCY Crossky C50S", new BluetoothAddress(0x1001)));
        var profile = Assert.IsType<QcyCrosskyC50sProfile>(matched);
        Assert.Equal("qcy-crossky-c50s", profile.ModelId);
        Assert.Equal("qcy", profile.Brand);
        Assert.Equal("QCY Crossky C50S", profile.DisplayName);
        Assert.Equal("qcy-crossky-c50s", profile.ImageKey);
        Assert.Equal(DeviceForm.Earbuds, profile.Form);
        Assert.False(profile.IsGeneric);
        Assert.False(profile.ManagesLeAudioLink);
        var service = new Guid("0000a001-0000-1000-8000-00805f9b34fb");
        Assert.Equal(service, QcyCrosskyC50sProfile.GattServiceId);
        Assert.Equal(new[] { service }, profile.ControlServiceUuids);
        Assert.False(RfcommChannelConnector.IsRfcommService(service));
        Assert.Contains(DeviceToggle.GamingMode, profile.Toggles);
        Assert.DoesNotContain(DeviceToggle.SpatialAudio, profile.Toggles);
    }

    [Fact]
    public void Profile_CapabilitiesStartUnknownAndSpatialOpensOnlyAfterConfirmation()
    {
        var profile = BuiltInProfiles.Create().OfType<QcyCrosskyC50sProfile>().Single();
        foreach (var capability in new[]
                 {
                     DeviceCapability.BatteryLevel, DeviceCapability.FirmwareInformation, DeviceCapability.GamingMode,
                     DeviceCapability.SpatialAudio, DeviceCapability.PromptVolume,
                 })
            Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(capability).Support);
        foreach (var capability in new[]
                 {
                     DeviceCapability.ChargingStatus, DeviceCapability.NoiseCancellation, DeviceCapability.Equalizer,
                     DeviceCapability.HeadTracking,
                 })
            Assert.Equal(CapabilitySupport.Unsupported, profile.Capabilities.Get(capability).Support);
        Assert.Same(SpatialAudioOptions.None, SpatialAudioOptions.For(profile, c => profile.Capabilities.IsAvailable(c, false)));

        var confirmed = profile.With(spatial: true);
        var options = SpatialAudioOptions.For(confirmed, c => confirmed.Capabilities.IsAvailable(c, false));
        Assert.True(options.IsAvailable);
        Assert.Equal(new[] { SpatialAudioMode.Off, SpatialAudioMode.Fixed }, options.Modes);
        Assert.False(options.LabelsFixed);
        Assert.Equal(CapabilitySupport.Supported, confirmed.Capabilities.Get(DeviceCapability.SpatialAudio).Support);
    }

    [Fact]
    public void CompanionName_MatchesClassicNameOrAppSuffix()
    {
        Assert.True(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "QCY Crossky C50S"));
        Assert.True(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "QCY Crossky C50S-APP"));
        Assert.True(QcyGattByteChannel.CompanionNameMatches("ＱＣＹ Crossky Ｃ５０Ｓ", "QCY Crossky C50S-APP"));
        Assert.True(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "ＱＣＹ Crossky C50S-ＡＰＰ"));
        Assert.False(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "\uD800"));
        Assert.True(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "qcy crossky c50s app"));
        Assert.False(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "QCY Crossky C50"));
        Assert.False(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "QCY Crossky C50S Pro"));
        Assert.False(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", "QCY ArcBuds Lite"));
        Assert.False(QcyGattByteChannel.CompanionNameMatches("QCY Crossky C50S", null));
    }

    [Fact]
    public void CompanionSelection_IgnoresServiceUuidsAndRequiresOneDistinctTarget()
    {
        var fee8 = new Guid("0000fee8-0000-1000-8000-00805f9b34fb");
        var target = new LeTarget(0x2001, false);
        var match = new LeAdvertisement(target, "QCY Crossky C50S-APP", new[] { fee8 });
        var unrelated = new LeAdvertisement(new LeTarget(0x2002, false), "QCY ArcBuds Lite", new[] { fee8 });

        var (selected, count) = QcyGattByteChannel.SelectCompanion("QCY Crossky C50S", new[] { match, unrelated });
        Assert.Equal(target, selected);
        Assert.Equal(1, count);

        var (duplicateTarget, duplicateCount) = QcyGattByteChannel.SelectCompanion("QCY Crossky C50S", new[] { match, match });
        Assert.Equal(target, duplicateTarget);
        Assert.Equal(1, duplicateCount);

        var secondTarget = new LeAdvertisement(new LeTarget(0x2003, true), "QCY Crossky C50S-APP", Array.Empty<Guid>());
        var (ambiguous, ambiguousCount) = QcyGattByteChannel.SelectCompanion("QCY Crossky C50S", new[] { match, secondTarget });
        Assert.Null(ambiguous);
        Assert.Equal(2, ambiguousCount);

        var (none, noneCount) = QcyGattByteChannel.SelectCompanion("QCY Crossky C50S", new[] { unrelated });
        Assert.Null(none);
        Assert.Equal(0, noneCount);
    }

    [Fact]
    public void Codec_DecodesRxMicroFramesFromSinglePartialAndCoalescedChunks()
    {
        byte[] battery = QcyFrameCodec.Frame(QcyFrameCodec.BatteryKind, new byte[] { 0x64, 0x64, 0x00 });
        byte[] firmware = QcyFrameCodec.Frame(QcyFrameCodec.FirmwareKind, new byte[] { 0x02, 0x03, 0x04, 0x02, 0x03, 0x04 });

        var single = new QcyFrameCodec().Feed(battery);
        var frame = Assert.Single(single);
        Assert.Equal(QcyFrameCodec.BatteryKind, frame.Kind);
        Assert.Equal(new byte[] { 0x64, 0x64, 0x00 }, frame.Payload);

        var partial = new QcyFrameCodec();
        for (int i = 0; i < battery.Length - 1; i++) Assert.Empty(partial.Feed(battery.AsSpan(i, 1)));
        var last = Assert.Single(partial.Feed(battery.AsSpan(battery.Length - 1)));
        Assert.Equal(new byte[] { 0x64, 0x64, 0x00 }, last.Payload);

        byte[] coalescedBytes = [.. battery, .. firmware];
        var coalesced = new QcyFrameCodec().Feed(coalescedBytes);
        Assert.Equal(2, coalesced.Count);
        Assert.Equal(QcyFrameCodec.BatteryKind, coalesced[0].Kind);
        Assert.Equal(QcyFrameCodec.FirmwareKind, coalesced[1].Kind);
    }

    [Fact]
    public void Codec_DecodesStateNotifyKindSeparatelyAndRejectsMalformedFrames()
    {
        Assert.NotEqual(QcyFrameCodec.StateKind, QcyFrameCodec.StateNotifyKind);
        byte[] notify = QcyFrameCodec.Frame(QcyFrameCodec.StateNotifyKind, RealState);
        var frame = Assert.Single(new QcyFrameCodec().Feed(notify));
        Assert.Equal(QcyFrameCodec.StateNotifyKind, frame.Kind);
        Assert.Equal(RealState, frame.Payload);
        Assert.Empty(new QcyFrameCodec().Feed([QcyFrameCodec.StateNotifyKind, 0x01, 0xFF]));

        var txFrames = QcyGattByteChannel.ParseTxFrames([QcyFrameCodec.StateNotifyKind, 0x00], out _, out bool txInvalid);
        Assert.Empty(txFrames);
        Assert.True(txInvalid);
    }

    [Fact]
    public void Codec_SkipsUnknownKindsAndInvalidLengthsWithoutCorruptingFollowingFrames()
    {
        byte[] unknown = QcyFrameCodec.Frame(0x7E, new byte[] { 0xAA, 0xBB, 0xCC });
        byte[] invalidLength = QcyFrameCodec.Frame(QcyFrameCodec.BatteryKind, new byte[] { 0x02 });
        byte[] battery = QcyFrameCodec.Frame(QcyFrameCodec.BatteryKind, new byte[] { 0x63, 0x64, 0x00 });

        var codec = new QcyFrameCodec();
        byte[] firstBytes = [.. unknown, .. battery];
        var first = codec.Feed(firstBytes);
        Assert.Single(first);
        Assert.Equal(QcyFrameCodec.BatteryKind, first[0].Kind);
        Assert.Equal(new byte[] { 0x63, 0x64, 0x00 }, first[0].Payload);

        byte[] secondBytes = [.. invalidLength, .. battery];
        var second = codec.Feed(secondBytes);
        var resynced = Assert.Single(second);
        Assert.Equal(QcyFrameCodec.BatteryKind, resynced.Kind);
        Assert.Equal(new QcyBatteryLevels(99, 100, null), QcyFrameCodec.ParseBattery(resynced.Payload));
    }

    [Fact]
    public void Codec_ParsesFirmwareVersions()
    {
        Assert.Equal("V2.3.4", QcyFrameCodec.ParseFirmware(new byte[] { 0x02, 0x03, 0x04, 0x02, 0x03, 0x04 }));
        Assert.Equal("L: V1.2.3 / R: V4.5.6", QcyFrameCodec.ParseFirmware(new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06 }));
        Assert.Null(QcyFrameCodec.ParseFirmware(new byte[] { 0x02, 0x03, 0x04, 0x02, 0x03 }));
        Assert.Null(QcyFrameCodec.ParseFirmware(new byte[] { 0x02, 0x03, 0x04, 0x02, 0x03, 0x04, 0x00 }));
        Assert.Null(QcyFrameCodec.ParseFirmware(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Codec_ParsesBatteryAndRejectsOutOfRangeOrBadLengths()
    {
        Assert.Equal(new QcyBatteryLevels(100, 100, null), QcyFrameCodec.ParseBattery(new byte[] { 0x64, 0x64, 0x00 }));
        Assert.Equal(new QcyBatteryLevels(100, 100, 76), QcyFrameCodec.ParseBattery(new byte[] { 0x64, 0x64, 0x4C }));
        Assert.Equal(new QcyBatteryLevels(99, 100, null), QcyFrameCodec.ParseBattery(new byte[] { 0x63, 0x64, 0x00 }));
        Assert.Equal(new QcyBatteryLevels(null, null, null), QcyFrameCodec.ParseBattery(new byte[] { 0x00, 0x00, 0x00 }));
        Assert.Null(QcyFrameCodec.ParseBattery(new byte[] { 0x65, 0x64, 0x00 }));
        Assert.Null(QcyFrameCodec.ParseBattery(new byte[] { 0x64, 0x65, 0x00 }));
        Assert.Null(QcyFrameCodec.ParseBattery(new byte[] { 0x64, 0x64, 0x65 }));
        Assert.Null(QcyFrameCodec.ParseBattery(new byte[] { 0x64, 0x64 }));
    }

    [Fact]
    public void Codec_ParsesRealStateTlvsAndRejectsMalformedReports()
    {
        Assert.Equal(33, RealState.Length);
        var fields = QcyFrameCodec.ParseState(RealState);
        Assert.NotNull(fields);
        Assert.Equal(new byte[] { 0x02 }, fields![0x10]);
        Assert.Equal(new byte[] { 0x0E, 0x0E, 0x10 }, fields[0x08]);
        Assert.Equal(new byte[] { 0x02 }, fields[0x09]);
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0x00, 0x00 }, fields[0x14]);
        Assert.Equal(new byte[] { 0x05, 0x00 }, fields[0x1F]);
        Assert.Equal(new byte[] { 0x0A, 0x10 }, fields[0x1D]);
        Assert.Equal(new byte[] { 0x02 }, fields[0x23]);
        Assert.Equal(new byte[] { 0x00 }, fields[0x2D]);
        Assert.False(QcyFrameCodec.ParseGamingMode(fields[0x09])!.Value);
        Assert.Equal(SpatialAudioMode.Off, QcyFrameCodec.ParseSpatialMode(fields[0x2D]));
        Assert.Equal(10, QcyFrameCodec.ParsePromptVolume(fields[0x1D]));

        Assert.Null(QcyFrameCodec.ParseState(RealState.AsSpan(1)));
        Assert.Null(QcyFrameCodec.ParseState(RealState[..^1]));
        var wrongLength = RealState.ToArray();
        wrongLength[1] ^= 0x01;
        Assert.Null(QcyFrameCodec.ParseState(wrongLength));
        Assert.Null(QcyFrameCodec.ParseState(new byte[] { 0xFF, 0x03, 0x09, 0x02, 0x01 }));
        Assert.Null(QcyFrameCodec.ParseState(new byte[] { 0xFF }));
        Assert.Null(QcyFrameCodec.ParseState(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Codec_ParsesVerifiedSettingValuesOnly()
    {
        Assert.True(QcyFrameCodec.ParseGamingMode(new byte[] { 0x01 }));
        Assert.False(QcyFrameCodec.ParseGamingMode(new byte[] { 0x02 }));
        Assert.Null(QcyFrameCodec.ParseGamingMode(new byte[] { 0x00 }));
        Assert.Null(QcyFrameCodec.ParseGamingMode(new byte[] { 0x01, 0x00 }));
        Assert.Equal(SpatialAudioMode.Off, QcyFrameCodec.ParseSpatialMode(new byte[] { 0x00 }));
        Assert.Equal(SpatialAudioMode.Fixed, QcyFrameCodec.ParseSpatialMode(new byte[] { 0x01 }));
        Assert.Null(QcyFrameCodec.ParseSpatialMode(new byte[] { 0x02 }));
        Assert.Null(QcyFrameCodec.ParseSpatialMode(new byte[] { 0x01, 0x00 }));
        Assert.Equal(6, QcyFrameCodec.ParsePromptVolume(new byte[] { 0x06, 0x10 }));
        Assert.Equal(10, QcyFrameCodec.ParsePromptVolume(new byte[] { 0x0A, 0x10 }));
        Assert.Equal(12, QcyFrameCodec.ParsePromptVolume(new byte[] { 0x0C, 0x10 }));
        Assert.Null(QcyFrameCodec.ParsePromptVolume(new byte[] { 0x08, 0x10 }));
        Assert.Null(QcyFrameCodec.ParsePromptVolume(new byte[] { 0x0A, 0x11 }));
        Assert.Null(QcyFrameCodec.ParsePromptVolume(new byte[] { 0x0A }));
    }

    [Fact]
    public void Codec_TxEncodersProduceExactMicroFrames()
    {
        Assert.Equal(new byte[] { 0x01, 0x00 }, QcyFrameCodec.EncodeReadFirmware());
        Assert.Equal(new byte[] { 0x02, 0x00 }, QcyFrameCodec.EncodeReadBattery());
        Assert.Equal(new byte[] { 0x03, 0x00 }, QcyFrameCodec.EncodeReadState());
        Assert.Equal(new byte[] { 0x04, 0x05, 0xFF, 0x03, 0x09, 0x01, 0x01 }, QcyFrameCodec.EncodeWriteCommand(0x09, new byte[] { 0x01 }));
        Assert.Equal(new byte[] { 0x04, 0x05, 0xFF, 0x03, 0x09, 0x01, 0x02 }, QcyFrameCodec.EncodeWriteCommand(0x09, new byte[] { 0x02 }));
        Assert.Equal(new byte[] { 0x04, 0x05, 0xFF, 0x03, 0x2D, 0x01, 0x00 }, QcyFrameCodec.EncodeWriteCommand(0x2D, new byte[] { 0x00 }));
        Assert.Equal(new byte[] { 0x04, 0x05, 0xFF, 0x03, 0x2D, 0x01, 0x01 }, QcyFrameCodec.EncodeWriteCommand(0x2D, new byte[] { 0x01 }));
        Assert.Equal(new byte[] { 0x04, 0x06, 0xFF, 0x04, 0x1D, 0x02, 0x06, 0x10 }, QcyFrameCodec.EncodeWriteCommand(0x1D, new byte[] { 0x06, 0x10 }));
        Assert.Equal(new byte[] { 0x04, 0x06, 0xFF, 0x04, 0x1D, 0x02, 0x0A, 0x10 }, QcyFrameCodec.EncodeWriteCommand(0x1D, new byte[] { 0x0A, 0x10 }));
        Assert.Equal(new byte[] { 0x04, 0x06, 0xFF, 0x04, 0x1D, 0x02, 0x0C, 0x10 }, QcyFrameCodec.EncodeWriteCommand(0x1D, new byte[] { 0x0C, 0x10 }));
    }

    [Fact]
    public void Codec_ParsesTxMicroFramesWithPartialCoalescedAndInvalidBytes()
    {
        byte[] firmware = QcyFrameCodec.EncodeReadFirmware();
        byte[] battery = QcyFrameCodec.EncodeReadBattery();
        byte[] write = QcyFrameCodec.EncodeWriteCommand(0x09, new byte[] { 0x01 });

        Assert.Empty(QcyGattByteChannel.ParseTxFrames(firmware.AsSpan(0, 1), out int headerConsumed, out bool headerInvalid));
        Assert.Equal(0, headerConsumed);
        Assert.False(headerInvalid);
        Assert.Empty(QcyGattByteChannel.ParseTxFrames(write.AsSpan(0, 4), out int partialConsumed, out bool partialInvalid));
        Assert.Equal(0, partialConsumed);
        Assert.False(partialInvalid);

        var writeFrames = QcyGattByteChannel.ParseTxFrames(write, out int writeConsumed, out bool writeInvalid);
        var writeFrame = Assert.Single(writeFrames);
        Assert.Equal(QcyFrameCodec.WriteKind, writeFrame.Kind);
        Assert.Equal(new byte[] { 0xFF, 0x03, 0x09, 0x01, 0x01 }, writeFrame.Payload);
        Assert.Equal(write.Length, writeConsumed);
        Assert.False(writeInvalid);

        byte[] readPair = [.. firmware, .. battery];
        var reads = QcyGattByteChannel.ParseTxFrames(readPair, out int pairConsumed, out bool pairInvalid);
        Assert.Equal(2, reads.Count);
        Assert.Equal(QcyFrameCodec.FirmwareKind, reads[0].Kind);
        Assert.Equal(QcyFrameCodec.BatteryKind, reads[1].Kind);
        Assert.Equal(readPair.Length, pairConsumed);
        Assert.False(pairInvalid);

        byte[] withTrailingPartial = [.. firmware, 0x03];
        var partialTail = QcyGattByteChannel.ParseTxFrames(withTrailingPartial, out int tailConsumed, out bool tailInvalid);
        Assert.Single(partialTail);
        Assert.Equal(firmware.Length, tailConsumed);
        Assert.False(tailInvalid);

        byte[] invalidHeader = new byte[] { 0x09, 0x00 };
        var resyncedHeader = QcyGattByteChannel.ParseTxFrames([.. invalidHeader, .. battery], out int headerResyncConsumed, out bool headerResyncInvalid);
        Assert.True(headerResyncInvalid);
        Assert.Single(resyncedHeader);
        Assert.Equal(QcyFrameCodec.BatteryKind, resyncedHeader[0].Kind);
        Assert.Equal(4, headerResyncConsumed);

        byte[] invalidLength = new byte[] { 0x04, 0x00 };
        var resyncedLength = QcyGattByteChannel.ParseTxFrames([.. invalidLength, .. battery], out int lengthResyncConsumed, out bool lengthResyncInvalid);
        Assert.True(lengthResyncInvalid);
        Assert.Single(resyncedLength);
        Assert.Equal(QcyFrameCodec.BatteryKind, resyncedLength[0].Kind);
        Assert.Equal(4, lengthResyncConsumed);

        byte[] tooLong = new byte[] { 0x04, 0xFB };
        var resyncedTooLong = QcyGattByteChannel.ParseTxFrames([.. tooLong, .. battery], out int tooLongConsumed, out bool tooLongInvalid);
        Assert.True(tooLongInvalid);
        Assert.Single(resyncedTooLong);
        Assert.Equal(QcyFrameCodec.BatteryKind, resyncedTooLong[0].Kind);
        Assert.Equal(4, tooLongConsumed);
    }

    [Fact]
    public async Task BatteryNotification_DoesNotCompleteAnExplicitRead()
    {
        var device = new FakeQcyDevice { Battery = [73, 65, 0] };
        device.BeforeBatteryReadReply = () => device.PushBattery([10, 20, 30]);
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal(73, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(65, store.Current.Battery.Right!.Value.Level);
        Assert.Null(store.Current.Battery.Case);
        Assert.Equal(StateSource.QueryResponse, store.Current.Battery.Left!.Source);
    }

    [Fact]
    public async Task Session_ReadsInitialStateAndUnlocksConfirmedCapabilities()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        Assert.Equal(DeviceConnectionState.ControlReady, store.Current.Connection);
        Assert.Equal("V2.3.4", store.Current.Firmware!.Value.Version);
        Assert.Equal(100, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(100, store.Current.Battery.Right!.Value.Level);
        Assert.Null(store.Current.Battery.Case);
        Assert.Equal(StateSource.QueryResponse, store.Current.Battery.Left!.Source);

        var profile = Assert.IsType<QcyCrosskyC50sProfile>(store.Current.Profile);
        Assert.True(profile.BatteryConfirmed);
        Assert.True(profile.FirmwareConfirmed);
        Assert.True(profile.GamingConfirmed);
        Assert.True(profile.SpatialConfirmed);
        Assert.True(profile.PromptVolumeConfirmed);
        foreach (var capability in new[]
                 {
                     DeviceCapability.BatteryLevel, DeviceCapability.FirmwareInformation, DeviceCapability.GamingMode,
                     DeviceCapability.SpatialAudio, DeviceCapability.PromptVolume,
                 })
            Assert.True(profile.Capabilities.IsAvailable(capability, false));

        var gaming = store.Current.Toggles[DeviceToggle.GamingMode]!;
        Assert.False(gaming.Value);
        Assert.Equal(StateSource.QueryResponse, gaming.Source);
        Assert.Equal(SpatialAudioMode.Off, store.Current.Spatial!.Value);
        Assert.Equal(StateSource.QueryResponse, store.Current.Spatial!.Source);

        var optionObserved = store.Current.Options[QcyDeviceController.PromptVolumeOptionId];
        var option = optionObserved.Value;
        Assert.Equal(10, option.Value);
        Assert.Equal("Qcy_PromptVolume", option.LabelKey);
        Assert.Equal(new[] { 6, 10, 12 }, option.Choices.Select(c => c.Value));
        Assert.Equal(new[] { "Qcy_PromptVolume_Low", "Qcy_PromptVolume_Medium", "Qcy_PromptVolume_High" }, option.Choices.Select(c => c.LabelKey));
        Assert.Equal(StateSource.QueryResponse, optionObserved.Source);
        Assert.Null(store.Current.PromptVolume);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Session_ReturnsFalseWhenBatteryOrStateDoesNotAnswer(bool silentBattery, bool silentState)
    {
        var device = new FakeQcyDevice { SilentBattery = silentBattery, SilentState = silentState };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.False(await controller.InitializeAsync(Ct));

        var profile = Assert.IsType<QcyCrosskyC50sProfile>(store.Current.Profile);
        Assert.False(profile.BatteryConfirmed);
        Assert.False(profile.FirmwareConfirmed);
        Assert.False(profile.GamingConfirmed);
        Assert.False(profile.SpatialConfirmed);
        Assert.False(profile.PromptVolumeConfirmed);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.BatteryLevel).Support);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.FirmwareInformation).Support);
        Assert.Null(store.Current.Battery.Left);
        Assert.Null(store.Current.Spatial);
        Assert.Empty(store.Current.Options);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Session_KeepsPromptVolumeUnknownWhenTlvMissingOrInvalid(bool removeTlv)
    {
        var device = new FakeQcyDevice();
        if (removeTlv) device.State.Remove(QcyFrameCodec.PromptVolumeTag);
        else device.State[QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x0A, 0x11 };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var profile = Assert.IsType<QcyCrosskyC50sProfile>(store.Current.Profile);
        Assert.False(profile.PromptVolumeConfirmed);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.PromptVolume).Support);
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.BatteryLevel, false));
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.GamingMode, false));
        Assert.True(profile.Capabilities.IsAvailable(DeviceCapability.SpatialAudio, false));
        Assert.False(store.Current.Options.ContainsKey(QcyDeviceController.PromptVolumeOptionId));
        int received = device.Received.Count;
        Assert.Equal(CommandStatus.Unsupported, (await controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, 10, Ct)).Status);
        Assert.Equal(received, device.Received.Count);
    }

    [Fact]
    public async Task Session_KeepsFirmwareUnknownWhenReportIsMalformed()
    {
        var device = new FakeQcyDevice { Firmware = new byte[] { 0x04, 0x00, 0x00, 0x00, 0x00 } };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var profile = Assert.IsType<QcyCrosskyC50sProfile>(store.Current.Profile);
        Assert.False(profile.FirmwareConfirmed);
        Assert.Equal(CapabilitySupport.Unknown, profile.Capabilities.Get(DeviceCapability.FirmwareInformation).Support);
        Assert.Null(store.Current.Firmware);
        Assert.Equal(100, store.Current.Battery.Left!.Value.Level);
    }

    [Fact]
    public async Task Battery_OutOfRangeReportDoesNotOverwriteStore()
    {
        var device = new FakeQcyDevice { Battery = new byte[] { 0x63, 0x64, 0x00 } };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        Assert.Equal(99, store.Current.Battery.Left!.Value.Level);

        device.Battery = new byte[] { 0x65, 0x64, 0x00 };
        var result = await controller.RefreshAsync(Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(99, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(100, store.Current.Battery.Right!.Value.Level);

        device.PushBattery(new byte[] { 0x65, 0x64, 0x00 });
        device.PushStateNotification(new Dictionary<byte, byte[]> { [QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x01 } });
        await WaitUntilAsync(() => store.Current.Spatial?.Value == SpatialAudioMode.Fixed);
        Assert.Equal(99, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(100, store.Current.Battery.Right!.Value.Level);
        Assert.Equal(StateSource.QueryResponse, store.Current.Battery.Left!.Source);
    }

    [Fact]
    public async Task Refresh_ReadsBatteryAndStateAndSkipsKnownFirmware()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int firmwareReads = device.Received.Count(r => r.Kind == QcyFrameCodec.FirmwareKind && r.Payload.Length == 0);
        int batteryReads = device.Received.Count(r => r.Kind == QcyFrameCodec.BatteryKind && r.Payload.Length == 0);
        int stateReads = device.Received.Count(r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0);
        Assert.Equal(1, firmwareReads);

        device.Battery = new byte[] { 0x50, 0x51, 0x4C };
        device.State[QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 };
        device.State[QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x01 };
        device.State[QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x06, 0x10 };

        var result = await controller.RefreshAsync(Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(80, store.Current.Battery.Left!.Value.Level);
        Assert.Equal(81, store.Current.Battery.Right!.Value.Level);
        Assert.Equal(76, store.Current.Battery.Case!.Value.Level);
        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(SpatialAudioMode.Fixed, store.Current.Spatial!.Value);
        Assert.Equal(6, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Value.Value);
        Assert.Equal(StateSource.QueryResponse, store.Current.Battery.Left!.Source);
        Assert.Equal(StateSource.QueryResponse, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Equal("V2.3.4", store.Current.Firmware!.Value.Version);
        Assert.Equal(firmwareReads, device.Received.Count(r => r.Kind == QcyFrameCodec.FirmwareKind && r.Payload.Length == 0));
        Assert.Equal(batteryReads + 1, device.Received.Count(r => r.Kind == QcyFrameCodec.BatteryKind && r.Payload.Length == 0));
        Assert.Equal(stateReads + 1, device.Received.Count(r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0));
    }

    [Fact]
    public async Task GamingMode_WritesThenReadsStateBack()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var result = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        Assert.True(result.IsSuccess, result.Detail);
        var frames = device.Received;
        int writeIndex = frames.ToList().FindLastIndex(r => r.Kind == QcyFrameCodec.WriteKind);
        Assert.True(writeIndex >= 0);
        Assert.Equal(new byte[] { 0xFF, 0x03, 0x09, 0x01, 0x01 }, frames[writeIndex].Payload);
        Assert.Contains(frames.Skip(writeIndex + 1), r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0);
        Assert.Equal(new byte[] { 0x01 }, device.State[QcyFrameCodec.GamingModeTag]);
        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Theory]
    [InlineData(SpatialAudioMode.Off, (byte)0x00)]
    [InlineData(SpatialAudioMode.Fixed, (byte)0x01)]
    public async Task SpatialAudio_WritesThenReadsStateBack(SpatialAudioMode mode, byte wire)
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var result = await controller.SetSpatialAudioAsync(mode, Ct);
        Assert.True(result.IsSuccess, result.Detail);
        var frames = device.Received;
        int writeIndex = frames.ToList().FindLastIndex(r => r.Kind == QcyFrameCodec.WriteKind);
        Assert.True(writeIndex >= 0);
        Assert.Equal(new byte[] { 0xFF, 0x03, 0x2D, 0x01, wire }, frames[writeIndex].Payload);
        Assert.Contains(frames.Skip(writeIndex + 1), r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0);
        Assert.Equal(new byte[] { wire }, device.State[QcyFrameCodec.SpatialAudioTag]);
        Assert.Equal(mode, store.Current.Spatial!.Value);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Spatial!.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task SpatialAudio_RejectsUnverifiedModeWithoutWriting()
    {
        var device = new FakeQcyDevice();
        var (controller, _) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int received = device.Received.Count;
        var result = await controller.SetSpatialAudioAsync(SpatialAudioMode.HeadTracking, Ct);
        Assert.Equal(CommandStatus.Unsupported, result.Status);
        Assert.Equal(received, device.Received.Count);
    }

    [Theory]
    [InlineData(6, (byte)0x06)]
    [InlineData(10, (byte)0x0A)]
    [InlineData(12, (byte)0x0C)]
    public async Task PromptVolumeOption_WritesThenReadsStateBack(int value, byte wire)
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        var result = await controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, value, Ct);
        Assert.True(result.IsSuccess, result.Detail);
        var frames = device.Received;
        int writeIndex = frames.ToList().FindLastIndex(r => r.Kind == QcyFrameCodec.WriteKind);
        Assert.True(writeIndex >= 0);
        Assert.Equal(new byte[] { 0xFF, 0x04, 0x1D, 0x02, wire, 0x10 }, frames[writeIndex].Payload);
        Assert.Contains(frames.Skip(writeIndex + 1), r => r.Kind == QcyFrameCodec.StateKind && r.Payload.Length == 0);
        Assert.Equal(new byte[] { wire, 0x10 }, device.State[QcyFrameCodec.PromptVolumeTag]);
        var optionObserved = store.Current.Options[QcyDeviceController.PromptVolumeOptionId];
        Assert.Equal(value, optionObserved.Value.Value);
        Assert.Equal(StateSource.CommandConfirmation, optionObserved.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task PromptVolumeOption_ConfirmsAfterStaleReadBack()
    {
        var device = new FakeQcyDevice { StaleStateReadsRemaining = 1 };
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var result = await controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, 6, Ct);
        Assert.Equal(CommandStatus.Success, result.Status);
        var optionObserved = store.Current.Options[QcyDeviceController.PromptVolumeOptionId];
        Assert.Equal(6, optionObserved.Value.Value);
        Assert.Equal(StateSource.CommandConfirmation, optionObserved.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(16)]
    public async Task PromptVolumeOption_InvalidValueRejectedWithoutWriting(int value)
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int received = device.Received.Count;
        var result = await controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, value, Ct);
        Assert.Equal(CommandStatus.Unsupported, result.Status);
        Assert.Equal(received, device.Received.Count);
        Assert.Equal(10, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Value.Value);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task PromptVolumeOption_UnknownIdRejectedWithoutWriting()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int received = device.Received.Count;
        var result = await controller.SetOptionAsync("qcy-unknown-option", 10, Ct);
        Assert.Equal(CommandStatus.Unsupported, result.Status);
        Assert.Equal(received, device.Received.Count);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task IgnoredWrite_ReturnsRejectedAndRollsBackOptimisticState()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Toggles[DeviceToggle.GamingMode]!;
        device.IgnoreWrites = true;

        var result = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        var after = store.Current.Toggles[DeviceToggle.GamingMode]!;
        Assert.Equal(before, after);
        Assert.NotNull(store.Current.LastError);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task SpatialAudio_IgnoredWriteRollsBackOptimisticState()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Spatial!;
        device.IgnoreWrites = true;

        var result = await controller.SetSpatialAudioAsync(SpatialAudioMode.Fixed, Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Spatial);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task PromptVolumeOption_IgnoredWriteRollsBackOptimisticState()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Options[QcyDeviceController.PromptVolumeOptionId];
        device.IgnoreWrites = true;

        var result = await controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, 12, Ct);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Options[QcyDeviceController.PromptVolumeOptionId]);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task WriteFailure_ReturnsTransportErrorAndRollsBackOptimisticState()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Toggles[DeviceToggle.GamingMode]!;
        device.WriteFailure = new IOException("write failed");

        var result = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        Assert.Equal(CommandStatus.TransportError, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Toggles[DeviceToggle.GamingMode]!);
        Assert.Equal(CommandStatus.TransportError, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task ReadBackTimeout_ReturnsTimeoutAndRollsBackOptimisticState()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Spatial!;
        device.SilentState = true;

        var result = await controller.SetSpatialAudioAsync(SpatialAudioMode.Fixed, Ct);
        Assert.Equal(CommandStatus.Timeout, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Spatial);
        Assert.NotNull(store.Current.LastError);
        Assert.Equal(CommandStatus.Timeout, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task UnsolicitedNotifications_UpdateBatteryAndStateAndIgnoreUnknownTags()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        device.PushBattery(new byte[] { 0x50, 0x51, 0x4C });
        await WaitUntilAsync(() => store.Current.Battery.Left?.Value.Level == 80);
        Assert.Equal(81, store.Current.Battery.Right!.Value.Level);
        Assert.Equal(76, store.Current.Battery.Case!.Value.Level);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Battery.Left!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Battery.Case!.Source);

        device.PushStateNotification(new Dictionary<byte, byte[]>
        {
            [QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 },
            [QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x01 },
            [QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x0C, 0x10 },
        });
        await WaitUntilAsync(() => store.Current.Toggles.TryGetValue(DeviceToggle.GamingMode, out var t) && t.Value
            && store.Current.Spatial?.Value == SpatialAudioMode.Fixed
            && store.Current.Options.TryGetValue(QcyDeviceController.PromptVolumeOptionId, out var o) && o.Value.Value == 12);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Spatial!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Source);

        var toggles = store.Current.Toggles;
        var spatial = store.Current.Spatial;
        var options = store.Current.Options;
        int changes = 0;
        store.StateChanged += (_, _) => Interlocked.Increment(ref changes);
        device.PushStateNotification(new Dictionary<byte, byte[]> { [0x7E] = new byte[] { 0x01, 0x02, 0x03 } });
        device.PushBattery(new byte[] { 0x51, 0x52, 0x4D });
        await WaitUntilAsync(() => Volatile.Read(ref changes) >= 1 && store.Current.Battery.Left?.Value.Level == 81);
        Assert.Equal(1, Volatile.Read(ref changes));
        Assert.Equal(82, store.Current.Battery.Right!.Value.Level);
        Assert.Equal(77, store.Current.Battery.Case!.Value.Level);
        Assert.Same(toggles, store.Current.Toggles);
        Assert.Same(spatial, store.Current.Spatial);
        Assert.Same(options, store.Current.Options);
    }

    [Fact]
    public async Task Reconnect_NewControllerReReadsInitialState()
    {
        var first = new FakeQcyDevice();
        var (firstController, firstStore) = Create(first);
        await using (firstController)
        {
            Assert.True(await firstController.InitializeAsync(Ct));
            Assert.False(firstStore.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        }

        var second = new FakeQcyDevice { Battery = new byte[] { 0x32, 0x33, 0x00 } };
        second.State[QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 };
        second.State[QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x01 };
        second.State[QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x06, 0x10 };
        var (secondController, secondStore) = Create(second);
        await using var session = secondController;
        Assert.True(await secondController.InitializeAsync(Ct));
        Assert.Equal(50, secondStore.Current.Battery.Left!.Value.Level);
        Assert.Equal(51, secondStore.Current.Battery.Right!.Value.Level);
        Assert.True(secondStore.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(SpatialAudioMode.Fixed, secondStore.Current.Spatial!.Value);
        Assert.Equal(6, secondStore.Current.Options[QcyDeviceController.PromptVolumeOptionId].Value.Value);
        Assert.Equal(3, second.Received.Count(r => r.Payload.Length == 0
            && r.Kind is QcyFrameCodec.FirmwareKind or QcyFrameCodec.BatteryKind or QcyFrameCodec.StateKind));
    }

    [Fact]
    public async Task StateNotify_UpdatesIdleStoreAndSkipsPendingFields()
    {
        var time = new QcyTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var device = new FakeQcyDevice { IgnoreWrites = true };
        var (controller, store) = Create(device, time: time);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));

        device.PushStateNotification(new Dictionary<byte, byte[]>
        {
            [QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 },
            [QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x01 },
            [QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x0C, 0x10 },
        });
        await WaitUntilAsync(() => store.Current.Toggles.TryGetValue(DeviceToggle.GamingMode, out var gaming) && gaming.Value
            && store.Current.Spatial?.Value == SpatialAudioMode.Fixed
            && store.Current.Options.TryGetValue(QcyDeviceController.PromptVolumeOptionId, out var option) && option.Value.Value == 12);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Spatial!.Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Source);
        Assert.Equal(StateSource.DeviceNotification, store.Current.LastUpdateSource);

        int readsBefore = StateReadCount(device);
        device.BeforeStateReadReply = () => device.PushStateNotification(new Dictionary<byte, byte[]>
        {
            [QcyFrameCodec.GamingModeTag] = new byte[] { 0x02 },
            [QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x00 },
        });
        var command = controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        await WaitUntilAsync(() => StateReadCount(device) == readsBefore + 1);
        await WaitUntilAsync(() => time.HasTimerDueWithin(TimeSpan.FromMilliseconds(150)));

        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(StateSource.Optimistic, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Single(store.Current.PendingCommands);
        Assert.Equal(SpatialAudioMode.Off, store.Current.Spatial!.Value);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Spatial!.Source);

        var result = await CompleteWithVirtualTimeAsync(command, time);
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(StateSource.DeviceNotification, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Equal(SpatialAudioMode.Off, store.Current.Spatial!.Value);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task StateNotify_DoesNotCompleteConfirmWriteBeforeRealStateRead()
    {
        var time = new QcyTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var device = new FakeQcyDevice { StaleStateReadsRemaining = 1 };
        var (controller, store) = Create(device, time: time);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        device.BeforeStateReadReply = () => device.PushStateNotification(new Dictionary<byte, byte[]>
        {
            [QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 },
        });
        int readsBefore = StateReadCount(device);

        var command = controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        await WaitUntilAsync(() => StateReadCount(device) == readsBefore + 1);
        await WaitUntilAsync(() => time.HasTimerDueWithin(TimeSpan.FromMilliseconds(150)));
        Assert.False(command.IsCompleted);
        Assert.Equal(readsBefore + 1, StateReadCount(device));

        time.Advance(TimeSpan.FromMilliseconds(150));
        var result = await command.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(readsBefore + 2, StateReadCount(device));
        Assert.True(store.Current.Toggles[DeviceToggle.GamingMode]!.Value);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Toggles[DeviceToggle.GamingMode]!.Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task StateNotify_WithTargetValueStillRejectedWhenRealReadIsOld()
    {
        var time = new QcyTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var device = new FakeQcyDevice { IgnoreWrites = true };
        var (controller, store) = Create(device, time: time);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        device.BeforeStateReadReply = () => device.PushStateNotification(new Dictionary<byte, byte[]>
        {
            [QcyFrameCodec.GamingModeTag] = new byte[] { 0x01 },
        });
        int readsBefore = StateReadCount(device);
        var before = store.Current.Toggles[DeviceToggle.GamingMode]!;

        var command = controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);
        var result = await CompleteWithVirtualTimeAsync(command, time);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(readsBefore + 5, StateReadCount(device));
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Toggles[DeviceToggle.GamingMode]!);
        Assert.Equal(CommandStatus.Rejected, store.Current.LastError!.Status);
    }

    [Fact]
    public async Task ConfirmWrite_RetryDelayUsesContextTime()
    {
        var time = new QcyTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var device = new FakeQcyDevice { StaleStateReadsRemaining = 1 };
        var (controller, store) = Create(device, time: time);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        int readsBefore = StateReadCount(device);

        var command = controller.SetOptionAsync(QcyDeviceController.PromptVolumeOptionId, 6, Ct);
        await WaitUntilAsync(() => StateReadCount(device) == readsBefore + 1);
        await WaitUntilAsync(() => time.HasTimerDueWithin(TimeSpan.FromMilliseconds(150)));
        Assert.False(command.IsCompleted);

        time.Advance(TimeSpan.FromMilliseconds(150));
        var result = await command.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.True(result.IsSuccess, result.Detail);
        Assert.Equal(readsBefore + 2, StateReadCount(device));
        Assert.Equal(6, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Value.Value);
        Assert.Equal(StateSource.CommandConfirmation, store.Current.Options[QcyDeviceController.PromptVolumeOptionId].Source);
        Assert.Empty(store.Current.PendingCommands);
    }

    [Fact]
    public async Task DisconnectDuringWriteReadBack_ReturnsNotConnectedAndRollsBack()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Toggles[DeviceToggle.GamingMode]!;
        device.SilentState = true;
        device.BeforeStateReadReply = () => device.Disconnect();

        var result = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);

        Assert.Equal(CommandStatus.NotConnected, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Toggles[DeviceToggle.GamingMode]!);
    }

    [Fact]
    public async Task CancellationDuringWriteReadBack_ReturnsCancelledAndRollsBack()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var before = store.Current.Spatial!;
        device.SilentState = true;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        device.BeforeStateReadReply = () => cancel.Cancel();

        var result = await controller.SetSpatialAudioAsync(SpatialAudioMode.Fixed, cancel.Token);

        Assert.Equal(CommandStatus.Cancelled, result.Status);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Equal(before, store.Current.Spatial);
    }

    [Fact]
    public async Task DeviceSwitchDuringWriteReadBack_ReturnsNotConnectedWithoutTouchingNewDevice()
    {
        var device = new FakeQcyDevice();
        var (controller, store) = Create(device);
        await using var session = controller;
        Assert.True(await controller.InitializeAsync(Ct));
        var other = new DeviceIdentity("dev-other", "Other Buds", new BluetoothAddress(0x2002));
        device.BeforeStateReadReply = () => store.Reset(DeviceState.Empty with { Device = other });

        var result = await controller.SetToggleAsync(DeviceToggle.GamingMode, true, Ct);

        Assert.Equal(CommandStatus.NotConnected, result.Status);
        Assert.Equal("dev-other", store.Current.Device?.DeviceId);
        Assert.Empty(store.Current.PendingCommands);
        Assert.Empty(store.Current.Toggles);
    }

    [Fact]
    public async Task ChannelLifecycle_HandsOffCleanupWhenOperationOutlivesDisposeWait()
    {
        int released = 0;
        var lifecycle = new GattChannelLifecycle(() => Interlocked.Increment(ref released));
        Assert.True(await lifecycle.EnterAsync(Ct));
        await lifecycle.DisposeAsync(TimeSpan.FromMilliseconds(50));
        Assert.Equal(0, Volatile.Read(ref released));
        Assert.True(lifecycle.LifetimeToken.IsCancellationRequested);

        await lifecycle.ExitAsync();
        Assert.Equal(1, Volatile.Read(ref released));

        await lifecycle.DisposeAsync(TimeSpan.FromMilliseconds(50));
        Assert.Equal(1, Volatile.Read(ref released));
        Assert.False(await lifecycle.EnterAsync(Ct));
    }

    [Fact]
    public async Task ChannelLifecycle_ReleasesImmediatelyWhenGateIsFree()
    {
        int released = 0;
        var lifecycle = new GattChannelLifecycle(() => Interlocked.Increment(ref released));
        await lifecycle.DisposeAsync(TimeSpan.FromMilliseconds(50));
        Assert.Equal(1, Volatile.Read(ref released));
        await lifecycle.DisposeAsync(TimeSpan.FromMilliseconds(50));
        Assert.Equal(1, Volatile.Read(ref released));
        Assert.False(await lifecycle.EnterAsync(Ct));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    [InlineData("ja-JP")]
    public void Localization_ContainsAllQcyPromptVolumeKeys(string culture)
    {
        string path = Path.Combine(RepositoryRoot(), "src", "EncoDeck.App", "Strings", culture, "Resources.resw");
        var document = XDocument.Load(path);
        var entries = document.Root!.Elements("data")
            .Where(e => e.Attribute("name") is not null)
            .ToDictionary(e => (string)e.Attribute("name")!, e => e.Element("value")?.Value ?? string.Empty);
        foreach (string key in new[] { "Qcy_PromptVolume", "Qcy_PromptVolume_Low", "Qcy_PromptVolume_Medium", "Qcy_PromptVolume_High" })
        {
            Assert.True(entries.TryGetValue(key, out string? value), $"{culture}: missing {key}");
            Assert.False(string.IsNullOrWhiteSpace(value), $"{culture}: empty {key}");
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EncoDeck.slnx"))) return dir.FullName;
        throw new DirectoryNotFoundException("EncoDeck.slnx not found above the test output.");
    }
}

/// <summary>
/// Strict in-memory QCY device: decodes the controller's TX micro-frames, answers reads with RX
/// micro-frames and applies <c>0x1001</c> writes unless told to ignore them. No write is acknowledged.
/// </summary>
internal sealed class FakeQcyDevice : IDuplexByteChannel
{
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private readonly Lock _gate = new();
    private readonly List<byte> _txBuffer = [];
    private readonly List<(byte Kind, byte[] Payload)> _received = [];
    private readonly CancellationTokenSource _disposed = new();

    public string Description => "fake qcy";

    public bool Silent { get; set; }
    public bool SilentFirmware { get; set; }
    public bool SilentBattery { get; set; }
    public bool SilentState { get; set; }
    public bool IgnoreWrites { get; set; }
    public int StaleStateReadsRemaining { get; set; }
    private KeyValuePair<byte, byte[]>[]? _lastAppliedState;
    public Exception? WriteFailure { get; set; }
    public Action? BeforeStateReadReply { get; set; }
    public Action? BeforeBatteryReadReply { get; set; }

    public byte[] Firmware { get; set; } = new byte[] { 0x02, 0x03, 0x04, 0x02, 0x03, 0x04 };
    public byte[] Battery { get; set; } = new byte[] { 0x64, 0x64, 0x00 };

    public Dictionary<byte, byte[]> State { get; } = new()
    {
        [QcyFrameCodec.GamingModeTag] = new byte[] { 0x02 },
        [QcyFrameCodec.SpatialAudioTag] = new byte[] { 0x00 },
        [QcyFrameCodec.PromptVolumeTag] = new byte[] { 0x0A, 0x10 },
    };

    public IReadOnlyList<(byte Kind, byte[] Payload)> Received
    {
        get { lock (_gate) return _received.ToList(); }
    }

    public void Receive(byte[] data) => _incoming.Writer.TryWrite(data);

    public void ReceiveFrame(byte kind, ReadOnlySpan<byte> payload) => Receive(QcyFrameCodec.Frame(kind, payload));

    public void PushBattery(byte[] raw) => ReceiveFrame(QcyFrameCodec.BatteryNotifyKind, raw);

    public void PushState(IEnumerable<KeyValuePair<byte, byte[]>> fields) =>
        ReceiveFrame(QcyFrameCodec.StateKind, BuildStatePayload(fields));

    public void PushStateNotification(IEnumerable<KeyValuePair<byte, byte[]>> fields) =>
        ReceiveFrame(QcyFrameCodec.StateNotifyKind, BuildStatePayload(fields));

    public void Disconnect() => _incoming.Writer.TryComplete();

    private byte[] BuildStatePayload(IEnumerable<KeyValuePair<byte, byte[]>> fields)
    {
        var snapshot = fields.ToArray();
        var body = new List<byte>();
        foreach (var (tag, value) in snapshot)
        {
            body.Add(tag);
            body.Add((byte)value.Length);
            body.AddRange(value);
        }
        byte[] payload = new byte[2 + body.Count];
        payload[0] = 0xFF;
        payload[1] = (byte)body.Count;
        body.CopyTo(payload, 2);
        return payload;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (WriteFailure is { } failure) throw failure;
        var frames = new List<(byte Kind, byte[] Payload)>();
        lock (_gate)
        {
            for (int i = 0; i < data.Length; i++) _txBuffer.Add(data.Span[i]);
            int offset = 0;
            while (_txBuffer.Count - offset >= 2)
            {
                byte kind = _txBuffer[offset];
                int length = _txBuffer[offset + 1];
                bool valid = kind switch
                {
                    QcyFrameCodec.FirmwareKind or QcyFrameCodec.BatteryKind or QcyFrameCodec.StateKind => length == 0,
                    QcyFrameCodec.WriteKind => length is > 0 and <= QcyFrameCodec.MaxWritePayload,
                    _ => false,
                };
                if (!valid) throw new IOException($"Unexpected QCY TX frame kind 0x{kind:X2} length {length}.");
                int total = 2 + length;
                if (_txBuffer.Count - offset < total) break;
                byte[] payload = new byte[length];
                _txBuffer.CopyTo(offset + 2, payload, 0, length);
                frames.Add((kind, payload));
                _received.Add((kind, payload));
                offset += total;
            }
            if (offset > 0) _txBuffer.RemoveRange(0, offset);
        }

        foreach (var (kind, payload) in frames)
        {
            switch (kind)
            {
                case QcyFrameCodec.FirmwareKind:
                    if (!Silent && !SilentFirmware) ReceiveFrame(QcyFrameCodec.FirmwareKind, Firmware);
                    break;
                case QcyFrameCodec.BatteryKind:
                    BeforeBatteryReadReply?.Invoke();
                    if (!Silent && !SilentBattery) ReceiveFrame(QcyFrameCodec.BatteryKind, Battery);
                    break;
                case QcyFrameCodec.StateKind:
                    BeforeStateReadReply?.Invoke();
                    if (!Silent && !SilentState)
                    {
                        KeyValuePair<byte, byte[]>[] state;
                        lock (_gate)
                        {
                            if (StaleStateReadsRemaining > 0 && _lastAppliedState is { } stale)
                            {
                                StaleStateReadsRemaining--;
                                state = stale;
                            }
                            else
                            {
                                state = State.ToArray();
                            }
                        }
                        ReceiveFrame(QcyFrameCodec.StateKind, BuildStatePayload(state));
                    }
                    break;
                case QcyFrameCodec.WriteKind:
                    ApplyWrite(payload);
                    break;
            }
        }
        return ValueTask.CompletedTask;
    }

    private void ApplyWrite(byte[] payload)
    {
        if (payload.Length < 4 || payload[0] != 0xFF) throw new IOException("Malformed QCY write payload.");
        int tlvLength = payload[1];
        int valueLength = payload[3];
        if (payload.Length != 4 + valueLength || tlvLength != 2 + valueLength)
            throw new IOException("Malformed QCY write TLV.");
        if (IgnoreWrites) return;
        lock (_gate)
        {
            _lastAppliedState = State.ToArray();
            State[payload[2]] = payload[4..];
        }
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);
        try
        {
            if (!await _incoming.Reader.WaitToReadAsync(linked.Token)) return 0;
        }
        catch (OperationCanceledException) when (_disposed.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return 0;
        }
        if (!_incoming.Reader.TryRead(out var chunk)) return 0;
        if (chunk.Length > buffer.Length)
        {
            chunk.AsSpan(0, buffer.Length).CopyTo(buffer.Span);
            var rest = chunk[buffer.Length..];
            _incoming.Writer.TryWrite(rest);
            return buffer.Length;
        }
        chunk.CopyTo(buffer.Span);
        return chunk.Length;
    }

    public ValueTask DisposeAsync()
    {
        _disposed.Cancel();
        _incoming.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Test clock whose timers fire only when <see cref="Advance"/> moves virtual time forward.</summary>
internal sealed class QcyTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<QcyTimer> _timers = [];
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate) return _now;
    }

    public bool HasTimerDueWithin(TimeSpan window)
    {
        lock (_gate)
        {
            var limit = _now + window;
            return _timers.Any(t => t.Due is { } due && due > _now && due <= limit);
        }
    }

    public void Advance(TimeSpan by)
    {
        List<(TimerCallback Callback, object? State)> due = [];
        lock (_gate)
        {
            _now += by;
            foreach (var timer in _timers.ToArray())
            {
                if (timer.Due is not { } dueAt || dueAt > _now) continue;
                timer.Due = timer.Period is { } period ? _now + period : null;
                due.Add((timer.Callback, timer.State));
            }
        }
        foreach (var (callback, state) in due) callback(state);
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new QcyTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private void Schedule(QcyTimer timer, TimeSpan dueTime, TimeSpan period)
    {
        lock (_gate)
        {
            if (timer.Disposed) return;
            if (!_timers.Contains(timer)) _timers.Add(timer);
            timer.Due = dueTime == Timeout.InfiniteTimeSpan ? null : _now + dueTime;
            timer.Period = period == Timeout.InfiniteTimeSpan ? null : period;
        }
    }

    private void Remove(QcyTimer timer)
    {
        lock (_gate)
        {
            timer.Disposed = true;
            timer.Due = null;
            _timers.Remove(timer);
        }
    }

    private sealed class QcyTimer(QcyTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public TimerCallback Callback { get; } = callback;
        public object? State { get; } = state;
        public DateTimeOffset? Due { get; set; }
        public TimeSpan? Period { get; set; }
        public bool Disposed { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (Disposed) return false;
            owner.Schedule(this, dueTime, period);
            return true;
        }

        public void Dispose() => owner.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
