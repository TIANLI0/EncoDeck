// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using EncoDeck.Core.State;

namespace EncoDeck.Protocol.Oppo;

/// <summary>0x0126 requests a time interval. Data arrives separately as 0x050A subtype 3.</summary>
internal static class OppoSpineHistory
{
    public static byte[] Request(DateTimeOffset since)
    {
        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, checked((uint)since.ToUnixTimeSeconds()));
        // An end time of zero means through the latest available record.
        return payload;
    }

    public static bool TryRead(ReadOnlySpan<byte> payload, DateTimeOffset since, DateTimeOffset now,
        out Dictionary<DateTimeOffset, SpineDuration> hours)
    {
        hours = [];
        if (payload.Length < 2 || payload[0] != 3 || payload.Length != 2 + 12 * payload[1]) return false;
        for (int i = 2; i < payload.Length; i += 12)
        {
            var start = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32LittleEndian(payload[i..]));
            if (start < since || start > now) continue;
            int good = BinaryPrimitives.ReadUInt16LittleEndian(payload[(i + 4)..]);
            int mild = BinaryPrimitives.ReadUInt16LittleEndian(payload[(i + 6)..]);
            int heavy = BinaryPrimitives.ReadUInt16LittleEndian(payload[(i + 8)..]);
            // The last field represents unclassified time. The app counts only classified
            // seconds, proportionally limiting over-reported buckets to one hour.
            int divisor = Math.Max(3600, good + mild + heavy);
            hours[start] = new(good * 3600 / divisor, mild * 3600 / divisor, heavy * 3600 / divisor);
        }
        return true;
    }
}
