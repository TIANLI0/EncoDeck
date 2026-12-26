// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Oppo.Models;

namespace EncoDeck.Tests.Protocol;

public partial class OppoDeviceControllerTests
{
    private static Harness WithSpine(byte calibration = 0)
    {
        var h = new Harness();
        h.Device.SpineCalibration = calibration;
        foreach (byte id in new byte[] { 0x22, 0x23, 0x24, 0x3C }) h.Device.Features[id] = 0;
        return h;
    }

    private static byte[] Hour(DateTimeOffset time, ushort normal = 2100, ushort mild = 720, ushort heavy = 180)
    {
        var data = new byte[14];
        data[0] = 3;
        data[1] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(2), checked((uint)time.ToUnixTimeSeconds()));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), normal);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), mild);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), heavy);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12), 600);
        return data;
    }

    [Theory]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, -1)]
    [InlineData(true, true, 255)]
    public async Task WindNoise_RequiresFirmwareBitWritePermissionAndValidStatus(bool bit, bool write, int report)
    {
        await using var h = new Harness();
        if (bit) h.Device.Capabilities[8] |= 0x40;
        if (!write) h.Device.Capabilities[0] &= 0x7F;
        if (report >= 0) h.Device.Features[0x3E] = (byte)report;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.Equal(bit && write, h.Device.Received.Any(f => f.Command == OppoCommand.QueryFeatureStatus && f.Payload.Skip(1).Contains((byte)0x3E)));
        Assert.False(h.Store.Current.Toggles.ContainsKey(DeviceToggle.WindNoiseReduction));
        Assert.Equal(CommandStatus.Unsupported, (await h.Controller.SetToggleAsync(DeviceToggle.WindNoiseReduction, false, Ct)).Status);
        Assert.DoesNotContain(h.Device.Received, f => f.Command == OppoCommand.SetFeature && f.Payload is [0x3E, ..]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WindNoise_IndependentOfAncAndVerifiedByReadback(bool apply)
    {
        await using var h = new Harness();
        h.Device.Capabilities[8] |= 0x40;
        h.Device.Features[0x3E] = 1;
        h.Device.ApplySets = apply;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True(h.Store.Current.Toggles[DeviceToggle.WindNoiseReduction].Value);
        var anc = h.Store.Current.NoiseControl;
        h.Device.Received.Clear();
        var result = await h.Controller.SetToggleAsync(DeviceToggle.WindNoiseReduction, false, Ct);
        Assert.Equal(apply, result.IsSuccess);
        Assert.Contains(h.Device.Received, f => f.Command == OppoCommand.SetFeature && f.Payload is [0x3E, 0]);
        Assert.Contains(h.Device.Received, f => f.Command == OppoCommand.QueryFeatureStatus && f.Payload is [1, 0x3E]);
        Assert.DoesNotContain(h.Device.Received, f => f.Command == 0x0404);
        Assert.Equal(anc, h.Store.Current.NoiseControl);
        Assert.Equal(!apply, h.Store.Current.Toggles[DeviceToggle.WindNoiseReduction].Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Spine_InitializationDoesNotReadHealthAndUnsupportedFirmwareCannotStart(bool capable)
    {
        await using var h = WithSpine();
        if (!capable) h.Device.Capabilities[5] &= 0xFE;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        if (!capable) Assert.Equal(CommandStatus.Unsupported, (await h.Controller.ReadSpineHistoryAsync(Ct)).Status);
        Assert.DoesNotContain(h.Device.Received, f => f.Command is OppoCommand.QuerySpineCalibration or OppoCommand.QuerySpineHistory
            || f.Command == OppoCommand.QueryFeatureStatus && f.Payload.Skip(1).Any(OppoDeviceController.IsSpineFeature));
        Assert.False(h.Store.Current.SpineHealth.Active);
        Assert.Equal(capable, h.Controller.Profile.Definition.FeatureSwitches.Any(f => f.Toggle == DeviceToggle.SpineMonitoring));
    }

    [Fact]
    public async Task Spine_ReusesCalibrationReportedByEarbudsWithoutStartingCalibration()
    {
        await using var h = WithSpine(1);
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.True(h.Store.Current.SpineHealth.Calibrated);
        Assert.DoesNotContain(h.Device.Received, f => f.Command is OppoCommand.SetFeature or OppoCommand.SetDetectionMode);
        Assert.Equal(CommandStatus.Rejected, (await h.Controller.SetToggleAsync(DeviceToggle.SpineFatigueReminder, true, Ct)).Status);
        Assert.True((await h.Controller.SetToggleAsync(DeviceToggle.SpineMonitoring, true, Ct)).IsSuccess);
        Assert.True((await h.Controller.SetToggleAsync(DeviceToggle.SpineFatigueReminder, true, Ct)).IsSuccess);
        Assert.True((await h.Controller.SetToggleAsync(DeviceToggle.SpineExerciseReminder, true, Ct)).IsSuccess);
        Assert.True((await h.Controller.SetToggleAsync(DeviceToggle.SpineReminderTone, true, Ct)).IsSuccess);
        Assert.DoesNotContain(h.Device.Received, f => f.Command == OppoCommand.SetDetectionMode);
    }

    [Fact]
    public async Task Spine_CalibrationFromPhoneWorksWithoutPcDetectionCapability()
    {
        await using var h = WithSpine(1);
        h.Device.Capabilities[2] &= 0xF7;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.True(h.Store.Current.SpineHealth.Calibrated);
        Assert.Equal(CommandStatus.Unsupported, (await h.Controller.CalibrateSpineAsync(Ct)).Status);
        Assert.True((await h.Controller.SetToggleAsync(DeviceToggle.SpineMonitoring, true, Ct)).IsSuccess);
        Assert.DoesNotContain(h.Device.Received, f => f.Command == OppoCommand.SetDetectionMode);
    }

    [Theory]
    [InlineData(0x06EC10)]
    [InlineData(0x067814)]
    public void Spine_ReportedCapabilitiesDoNotDependOnFirmwareVersionString(int product)
    {
        var model = OppoModels.FindByProductId((uint)product)!;
        var caps = new OppoCapabilityBitmap(Convert.FromHexString("FF775AEEEE8FA65F5700000000000000"));
        var adapted = model.Adapt(caps, null).Adapt(caps, 116);
        Assert.Single(adapted.FeatureSwitches, f => f.Toggle == DeviceToggle.SpineMonitoring);
        Assert.Single(adapted.FeatureSwitches, f => f.Toggle == DeviceToggle.WindNoiseReduction);
        Assert.DoesNotContain(OppoModels.GenericOppo.Adapt(caps, 116).FeatureSwitches, f => f.Toggle == DeviceToggle.WindNoiseReduction);
    }

    [Fact]
    public async Task Spine_UnknownCalibrationAndSingleEarCannotTriggerDetection()
    {
        await using var h = WithSpine(0xFF);
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.Null(h.Store.Current.SpineHealth.Calibrated);
        Assert.False((await h.Controller.CalibrateSpineAsync(Ct)).IsSuccess);
        h.Device.SpineCalibration = 0;
        h.Device.Wear[0] = 4;
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.False(h.Store.Current.SpineHealth.Calibrated);
        Assert.False((await h.Controller.CalibrateSpineAsync(Ct)).IsSuccess);
        Assert.DoesNotContain(h.Device.Received, f => f.Command == OppoCommand.SetDetectionMode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Spine_CalibrationRequiresSensorResult(int result)
    {
        await using var h = WithSpine();
        h.Device.SpineResult = (byte)result;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.False((await h.Controller.SetToggleAsync(DeviceToggle.SpineMonitoring, true, Ct)).IsSuccess);
        Assert.Equal(result == 0, (await h.Controller.CalibrateSpineAsync(Ct)).IsSuccess);
        Assert.Equal(result == 0, h.Store.Current.SpineHealth.Calibrated);
        Assert.False(h.Store.Current.SpineHealth.Calibrating);
        Assert.Contains(h.Device.Received, f => f.Command == OppoCommand.SetDetectionMode && f.Payload is [6, 1]);
    }

    [Fact]
    public async Task Spine_CancelAfterAckStopsSensor()
    {
        await using var h = WithSpine();
        h.Device.SpineResult = null;
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var task = h.Controller.CalibrateSpineAsync(cancel.Token);
        for (int i = 0; i < 100; i++)
        {
            lock (h.Device.Received)
                if (h.Device.Received.Any(f => f.Command == OppoCommand.SetDetectionMode)) break;
            await Task.Delay(10, Ct);
        }
        Assert.False(task.IsCompleted);
        cancel.Cancel();
        Assert.Equal(CommandStatus.Cancelled, (await task).Status);
        Assert.Contains(h.Device.Received, f => f.Command == OppoCommand.SetDetectionMode && f.Payload is [6, 0]);
        Assert.False(h.Store.Current.SpineHealth.Calibrated);
    }

    [Fact]
    public async Task Spine_SevenDaysDuplicatePagesMissingTimeAndPartialUpdates()
    {
        await using var h = WithSpine(1);
        var now = DateTimeOffset.Now;
        var first = SpineHealthState.StartOfWeek(TimeProvider.System);
        var past = first.AddHours(1);
        h.Device.SpinePages = [Hour(first.AddHours(-1)), Hour(past, 3600, 3600, 0), Hour(now), Hour(now), Hour(now.AddDays(1)), [3, 0]];
        Assert.True(await h.Controller.InitializeAsync(Ct));
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        var request = Assert.Single(h.Device.Received, f => f.Command == OppoCommand.QuerySpineHistory);
        Assert.Equal(first.ToUnixTimeSeconds(), (long)BinaryPrimitives.ReadUInt32LittleEndian(request.Payload));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(request.Payload.AsSpan(4)));
        var data = h.Store.Current.SpineHealth;
        Assert.Equal(2, data.Hours.Count);
        Assert.Equal(3600, data.ForDay(past.Date, TimeZoneInfo.Local).WearSeconds);
        Assert.Equal(3000, data.ForDay(now.Date, TimeZoneInfo.Local).WearSeconds);
        Assert.Equal(30, data.ForDay(now.Date, TimeZoneInfo.Local).HeadDownPercent);
        Assert.Null(data.ForDay(now.Date.AddDays(-1), TimeZoneInfo.Local).HeadDownPercent);
        h.Device.SpinePages = [Hour(now, 0, 0, 100), [3, 1, 0]];
        Assert.False((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        Assert.Equal(data.Hours, h.Store.Current.SpineHealth.Hours);
        h.Device.SpinePages = [Hour(now, 0, 0, 100), [3, 0]];
        Assert.True((await h.Controller.ReadSpineHistoryAsync(Ct)).IsSuccess);
        data = h.Store.Current.SpineHealth;
        Assert.Equal(2, data.Hours.Count);
        Assert.Equal(100, data.ForDay(now.Date, TimeZoneInfo.Local).HeadDownPercent);
        Assert.Equal(3600, data.ForDay(past.Date, TimeZoneInfo.Local).WearSeconds);
    }

    [Fact]
    public void Spine_FrameLogsNeverContainHealthPayloads()
    {
        OppoFrame[] frames =
        [
            new(OppoCommand.QuerySpineHistory, 1, [1, 2, 3, 4, 0, 0, 0, 0]),
            new(OppoCommand.SpineNotification, 1, Hour(DateTimeOffset.Now)),
            new(0x8129, 1, [0, 1]), new(0x040D, 1, [6, 1]), new(0x0403, 1, [0x22, 1]),
            new(0x810D, 1, [0, 2, 4, 1, 0x24, 1]), new(0x0503, 1, [1, 0x3C, 1]),
        ];
        Assert.All(frames, f => Assert.StartsWith("<redacted ", OppoRedaction.PayloadHex(f)));
        Assert.False(OppoRedaction.IsSensitive(new(0x810D, 1, [0, 1, 0x3E, 1])));
    }
}
