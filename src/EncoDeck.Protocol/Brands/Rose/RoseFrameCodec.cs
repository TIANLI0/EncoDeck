// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Protocol.Brands.Rose;

/// <summary>One length-tagged value in a ROSE response: <c>[itemLen][command][data…]</c>, itemLen = 1 + data.Length.</summary>
public readonly record struct RoseLtv(byte Command, byte[] Data);

/// <summary>One decoded ROSE response frame: sequence byte plus every LTV item in its body.</summary>
public sealed record RoseFrame(byte Seq, IReadOnlyList<RoseLtv> Items);

/// <summary>
/// ROSE framing over the private RFCOMM SPP service.
/// TX: <c>FF seq len payload… sum8 AA</c>, sum8 over FF + seq + len + payload.
/// RX: <c>DD seq LTV… sum8 AA</c>, no outer length, sum8 over DD + seq + all LTV bytes.
/// </summary>
public sealed class RoseFrameCodec
{
    private const byte TxHead = 0xFF;
    private const byte TxTail = 0xAA;
    private const byte RxHead = 0xDD;
    private const byte RxTail = 0xAA;

    public const int MaxPayloadLength = 250;
    public const int MaxItemLength = 64;
    public const int MaxFrameLength = 256;

    private readonly List<byte> _buffer = [];

    /// <summary>Encodes a host command payload as a TX frame.</summary>
    public static byte[] Encode(byte seq, ReadOnlySpan<byte> payload)
    {
        if (payload.Length is < 1 or > MaxPayloadLength)
            throw new ArgumentOutOfRangeException(nameof(payload), "A ROSE payload must be 1 to 250 bytes.");
        byte[] frame = new byte[payload.Length + 5];
        frame[0] = TxHead;
        frame[1] = seq;
        frame[2] = (byte)payload.Length;
        payload.CopyTo(frame.AsSpan(3));
        int sum = TxHead + seq + payload.Length;
        foreach (byte b in payload) sum += b;
        frame[^2] = (byte)(sum & 0xFF);
        frame[^1] = TxTail;
        return frame;
    }

    /// <summary>Feeds arbitrary chunks and returns every complete, checksum-valid RX frame found.</summary>
    public IReadOnlyList<RoseFrame> Feed(ReadOnlySpan<byte> data)
    {
        _buffer.AddRange(data);
        var frames = new List<RoseFrame>();
        while (true)
        {
            while (_buffer.Count > 0 && _buffer[0] != RxHead) _buffer.RemoveAt(0);
            if (_buffer.Count < 2) break;

            bool emitted = false;
            bool wait = false;
            int pos = 2;
            while (true)
            {
                if (pos >= _buffer.Count)
                {
                    wait = true;
                    break;
                }
                int itemLen = _buffer[pos];
                if (itemLen == 0 || itemLen > MaxItemLength) break;
                int next = pos + 1 + itemLen;
                if (next + 2 > MaxFrameLength) break;
                if (next + 2 > _buffer.Count)
                {
                    wait = true;
                    break;
                }
                if (_buffer[next + 1] == RxTail)
                {
                    if (_buffer[next] == Sum8(_buffer, next))
                    {
                        frames.Add(new RoseFrame(_buffer[1], ParseRange(_buffer, 2, next)));
                        _buffer.RemoveRange(0, next + 2);
                        emitted = true;
                    }
                    // A footer after a bad checksum means this candidate frame is corrupted; resync now
                    // instead of reading the corrupted checksum byte as another LTV length.
                    break;
                }
                pos = next;
            }
            if (emitted) continue;
            if (wait) break;
            // Invalid LTV length or a non-matching checksum: drop this sync byte and rescan for the next 0xDD.
            _buffer.RemoveAt(0);
        }
        return frames;
    }

    private static byte Sum8(List<byte> buffer, int end)
    {
        int sum = 0;
        for (int i = 0; i < end; i++) sum += buffer[i];
        return (byte)(sum & 0xFF);
    }

    private static IReadOnlyList<RoseLtv> ParseRange(List<byte> buffer, int start, int end)
    {
        var items = new List<RoseLtv>();
        int pos = start;
        while (pos < end)
        {
            int len = buffer[pos];
            byte command = buffer[pos + 1];
            byte[] value = new byte[len - 1];
            for (int i = 0; i < value.Length; i++) value[i] = buffer[pos + 2 + i];
            items.Add(new RoseLtv(command, value));
            pos += 1 + len;
        }
        return items;
    }

    /// <summary>Flattens the decoded items into their wire LTV body for a batch packet.</summary>
    internal static byte[] SerializeLtvs(IReadOnlyList<RoseLtv> items)
    {
        var body = new List<byte>();
        foreach (var item in items)
        {
            body.Add((byte)(1 + item.Data.Length));
            body.Add(item.Command);
            body.AddRange(item.Data);
        }
        return [.. body];
    }

    /// <summary>Parses a flattened LTV body produced by <see cref="SerializeLtvs"/>.</summary>
    internal static IReadOnlyList<RoseLtv> ParseLtvs(ReadOnlySpan<byte> body)
    {
        var items = new List<RoseLtv>();
        int pos = 0;
        while (pos + 1 < body.Length)
        {
            int len = body[pos];
            if (len == 0 || pos + 1 + len > body.Length) return [];
            byte command = body[pos + 1];
            byte[] value = body.Slice(pos + 2, len - 1).ToArray();
            items.Add(new RoseLtv(command, value));
            pos += 1 + len;
        }
        return pos == body.Length ? items : [];
    }
}
