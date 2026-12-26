// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Protocol.Oppo;

/// <summary>
/// Removes personal data from frames before they are logged or written to a diagnostic report.
/// Known sensitive payloads:
/// <list type="bullet">
/// <item>Device event 0x06 / connected-device list: Bluetooth addresses and names of the user's phones/PCs.</item>
/// <item>Handshake response: carries a 16-byte value of unknown meaning that may identify the unit.</item>
/// </list>
/// </summary>
public static class OppoRedaction
{
    public static bool IsSensitive(OppoFrame frame)
    {
        if (IsSpineFrame(frame)) return true;
        var p = frame.Payload;
        return frame.Command switch
        {
            OppoCommand.DeviceEvent => p.Length > 0 && p[0] == OppoEventCode.ConnectedDevices,
            _ when frame.Command == OppoCommand.ResponseOf(OppoCommand.Handshake) => p.Length > 1,
            _ when frame.Command == OppoCommand.ResponseOf(OppoCommand.QueryConnectedDevices) => p.Length > 1,
            _ => false,
        };
    }

    private static bool IsSpineFrame(OppoFrame frame)
    {
        var p = frame.Payload;
        if ((frame.Command & 0x7FFF) is OppoCommand.SpineNotification or OppoCommand.QuerySpineHistory or OppoCommand.QuerySpineCalibration)
            return true;
        if (frame.Command == OppoCommand.SetDetectionMode && p is [6, ..]) return true;
        if (frame.Command == OppoCommand.SetFeature && p.Length > 0) return OppoDeviceController.IsSpineFeature(p[0]);
        if (frame.Command == OppoCommand.QueryFeatureStatus) return p.Skip(1).Any(OppoDeviceController.IsSpineFeature);
        int offset = frame.Command == OppoCommand.ResponseOf(OppoCommand.QueryFeatureStatus) ? 2
            : frame.Command == OppoCommand.FeatureChangedNotification ? 1 : -1;
        if (offset < 0) return false;
        for (int i = offset; i < p.Length; i += 2)
            if (OppoDeviceController.IsSpineFeature(p[i])) return true;
        return false;
    }

    /// <summary>Payload as hex with sensitive bytes masked, keeping the leading structure bytes.</summary>
    public static string PayloadHex(OppoFrame frame)
    {
        if (!IsSensitive(frame)) return Convert.ToHexString(frame.Payload);
        int keep = IsSpineFrame(frame) ? 0 : Math.Min(2, frame.Payload.Length);
        return Convert.ToHexString(frame.Payload, 0, keep) + $"<redacted {frame.Payload.Length - keep} bytes>";
    }

    /// <summary>Whole frame as hex with sensitive payload bytes masked.</summary>
    public static string FrameHex(OppoFrame frame)
    {
        if (!IsSensitive(frame)) return Convert.ToHexString(frame.Encode());
        var header = frame.Encode().AsSpan(0, OppoFrame.HeaderLength);
        return Convert.ToHexString(header) + PayloadHex(frame);
    }
}
