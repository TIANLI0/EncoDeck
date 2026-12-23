// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.State;

namespace EncoDeck.Protocol.Brands.Qcy;

/// <summary>One decoded RX micro-frame with its read or notification kind and raw payload.</summary>
public readonly record struct QcyFrame(byte Kind, byte[] Payload);

/// <summary>Battery percentages parsed from a <c>0x0008</c> report; null means the slot reported 0.</summary>
public sealed record QcyBatteryLevels(int? Left, int? Right, int? Case);

/// <summary>
/// Micro-framing shared between the QCY GATT channel and controller: <c>[kind:1][len:1][payload:len]</c>.
/// TX kind 1/2/3 read firmware/battery/state and kind 4 writes a command; RX kinds 1/2/3 carry the raw
/// bytes read from characteristics <c>0x0007</c>, <c>0x0008</c> and <c>0x1002</c>.
/// RX kinds 0x12 and 0x13 carry unsolicited battery and state notifications.
/// </summary>
public sealed class QcyFrameCodec
{
    public const byte FirmwareKind = 0x01;
    public const byte BatteryKind = 0x02;
    public const byte StateKind = 0x03;
    public const byte WriteKind = 0x04;
    public const byte BatteryNotifyKind = 0x12;
    public const byte StateNotifyKind = 0x13;

    public const byte GamingModeTag = 0x09;
    public const byte PromptVolumeTag = 0x1D;
    public const byte SpatialAudioTag = 0x2D;
    public const byte PromptVolumeScale = 0x10;

    /// <summary>Largest GATT write payload accepted for one TX write command.</summary>
    public const int MaxWritePayload = 250;

    private readonly List<byte> _pending = [];

    /// <summary>Encodes one RX micro-frame; the payload must fit the one-byte length field.</summary>
    public static byte[] Frame(byte kind, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(payload));
        byte[] frame = new byte[2 + payload.Length];
        frame[0] = kind;
        frame[1] = (byte)payload.Length;
        payload.CopyTo(frame.AsSpan(2));
        return frame;
    }

    /// <summary>Decodes complete RX micro-frames from arbitrary chunks; unknown kinds are skipped by their length.</summary>
    public IReadOnlyList<QcyFrame> Feed(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++) _pending.Add(data[i]);
        var frames = new List<QcyFrame>();
        int offset = 0;
        while (_pending.Count - offset >= 2)
        {
            byte kind = _pending[offset];
            int length = _pending[offset + 1];
            int total = 2 + length;
            if (kind is FirmwareKind or BatteryKind or BatteryNotifyKind or StateKind or StateNotifyKind)
            {
                bool validLength = kind switch
                {
                    FirmwareKind => length == 6,
                    BatteryKind or BatteryNotifyKind => length == 3,
                    StateKind or StateNotifyKind => length is >= 2 and <= 250,
                    _ => false,
                };
                if (!validLength)
                {
                    // Drop only the first byte so a corrupt length cannot swallow the next valid frame.
                    offset++;
                    continue;
                }
                if (_pending.Count - offset < total) break;
                byte[] payload = new byte[length];
                _pending.CopyTo(offset + 2, payload, 0, length);
                frames.Add(new QcyFrame(kind, payload));
            }
            else
            {
                if (_pending.Count - offset < total) break;
            }
            offset += total;
        }
        if (offset > 0) _pending.RemoveRange(0, offset);
        return frames;
    }

    public static byte[] EncodeReadFirmware() => [FirmwareKind, 0x00];

    public static byte[] EncodeReadBattery() => [BatteryKind, 0x00];

    public static byte[] EncodeReadState() => [StateKind, 0x00];

    /// <summary>
    /// TX write command to <c>0x1001</c>: micro-frame <c>04 len</c> around the payload
    /// <c>FF (2 + value.Length) tag value.Length value…</c>.
    /// </summary>
    public static byte[] EncodeWriteCommand(byte tag, ReadOnlySpan<byte> value)
    {
        if (value.Length > MaxWritePayload - 4) throw new ArgumentOutOfRangeException(nameof(value));
        byte[] frame = new byte[6 + value.Length];
        frame[0] = WriteKind;
        frame[1] = (byte)(4 + value.Length);
        frame[2] = 0xFF;
        frame[3] = (byte)(2 + value.Length);
        frame[4] = tag;
        frame[5] = (byte)value.Length;
        value.CopyTo(frame.AsSpan(6));
        return frame;
    }

    /// <summary><c>0x0007</c>: six bytes, three version bytes per earbud; equal sides share one version.</summary>
    public static string? ParseFirmware(ReadOnlySpan<byte> data)
    {
        if (data.Length != 6) return null;
        string left = $"V{data[0]}.{data[1]}.{data[2]}";
        string right = $"V{data[3]}.{data[4]}.{data[5]}";
        return left == right ? left : $"L: {left} / R: {right}";
    }

    /// <summary><c>0x0008</c>: left, right and case percentages; 0 means not reported, anything over 100 rejects the frame.</summary>
    public static QcyBatteryLevels? ParseBattery(ReadOnlySpan<byte> data)
    {
        if (data.Length != 3 || data[0] > 100 || data[1] > 100 || data[2] > 100) return null;
        static int? Level(byte value) => value == 0 ? null : value;
        return new QcyBatteryLevels(Level(data[0]), Level(data[1]), Level(data[2]));
    }

    /// <summary>
    /// <c>0x1002</c> state report: <c>FF length body…</c> where the body is a complete list of
    /// <c>[tag:1][len:1][value:len]</c> TLVs. Returns null on a bad header, length mismatch or truncated TLV.
    /// </summary>
    public static Dictionary<byte, byte[]>? ParseState(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2 || data[0] != 0xFF) return null;
        int length = data[1];
        if (data.Length != 2 + length) return null;
        var fields = new Dictionary<byte, byte[]>();
        var body = data[2..];
        while (!body.IsEmpty)
        {
            if (body.Length < 2) return null;
            int size = body[1];
            if (body.Length < 2 + size) return null;
            fields[body[0]] = body.Slice(2, size).ToArray();
            body = body[(2 + size)..];
        }
        return fields;
    }

    /// <summary>TLV <c>0x09</c>: 0x01 on, 0x02 off.</summary>
    public static bool? ParseGamingMode(ReadOnlySpan<byte> value)
    {
        if (value.Length != 1) return null;
        return value[0] switch { 0x01 => true, 0x02 => false, _ => null };
    }

    /// <summary>TLV <c>0x2D</c>: 0x00 off, 0x01 fixed spatial audio.</summary>
    public static SpatialAudioMode? ParseSpatialMode(ReadOnlySpan<byte> value)
    {
        if (value.Length != 1) return null;
        return value[0] switch
        {
            0x00 => SpatialAudioMode.Off,
            0x01 => SpatialAudioMode.Fixed,
            _ => null,
        };
    }

    /// <summary>TLV <c>0x1D</c>: prompt volume level (0x06/0x0A/0x0C) followed by the fixed 0x10 scale byte.</summary>
    public static int? ParsePromptVolume(ReadOnlySpan<byte> value)
    {
        if (value.Length != 2 || value[1] != PromptVolumeScale) return null;
        return value[0] switch { 0x06 => 6, 0x0A => 10, 0x0C => 12, _ => null };
    }
}
