using System.Buffers.Binary;
using System.Text;

namespace CockpitLightBridge.Core.Sources.XPlane;

/// <summary>
/// X-Plane's UDP "RREF" dataref subscription messages (X-Plane 10 and later, including 12).
/// <para>Request, sent to the sim's port (49000 by default), 413 bytes:
/// <c>"RREF\0"</c>, int32 frequency (times per second, 0 = stop), int32 index (our id for the
/// dataref), then the dataref path, null-padded to 400 bytes.</para>
/// <para>Reply, sent back to the requesting socket: <c>"RREF"</c> + 1 byte, then any number of
/// (int32 index, float32 value) pairs, little-endian.</para>
/// </summary>
public static class XPlaneRref
{
    public const int RequestLength = 413;
    public const int DatarefFieldLength = 400;
    private const int HeaderLength = 5;

    public static byte[] EncodeRequest(int frequencyHz, int index, string dataref)
    {
        var buffer = new byte[RequestLength];
        Encoding.ASCII.GetBytes("RREF").CopyTo(buffer, 0);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(5), frequencyHz);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(9), index);
        var path = Encoding.ASCII.GetBytes(dataref);
        if (path.Length >= DatarefFieldLength)
            throw new ArgumentException($"Dataref is longer than {DatarefFieldLength - 1} characters.", nameof(dataref));
        path.CopyTo(buffer, 13);
        return buffer;
    }

    /// <summary>Decodes a request (used by the emulator and tests).</summary>
    public static bool TryDecodeRequest(ReadOnlySpan<byte> packet, out int frequencyHz, out int index, out string dataref)
    {
        frequencyHz = index = 0;
        dataref = "";
        if (packet.Length < 13 || !IsHeader(packet, "RREF")) return false;
        frequencyHz = BinaryPrimitives.ReadInt32LittleEndian(packet[5..]);
        index = BinaryPrimitives.ReadInt32LittleEndian(packet[9..]);
        var field = packet[13..Math.Min(packet.Length, RequestLength)];
        var end = field.IndexOf((byte)0);
        dataref = Encoding.ASCII.GetString(end >= 0 ? field[..end] : field);
        return true;
    }

    public static byte[] EncodeReply(IEnumerable<(int Index, float Value)> values)
    {
        var list = values.ToList();
        var buffer = new byte[HeaderLength + list.Count * 8];
        Encoding.ASCII.GetBytes("RREF,").CopyTo(buffer, 0);
        for (var i = 0; i < list.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(HeaderLength + i * 8), list[i].Index);
            BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(HeaderLength + i * 8 + 4), list[i].Value);
        }
        return buffer;
    }

    /// <summary>Calls <paramref name="onValue"/> for each (index, value) pair in a reply. Returns false if it isn't an RREF reply.</summary>
    public static bool TryDecodeReply(ReadOnlySpan<byte> packet, Action<int, float> onValue)
    {
        if (packet.Length < HeaderLength || !IsHeader(packet, "RREF")) return false;
        for (var offset = HeaderLength; offset + 8 <= packet.Length; offset += 8)
        {
            onValue(BinaryPrimitives.ReadInt32LittleEndian(packet[offset..]),
                    BinaryPrimitives.ReadSingleLittleEndian(packet[(offset + 4)..]));
        }
        return true;
    }

    private static bool IsHeader(ReadOnlySpan<byte> packet, string header)
    {
        for (var i = 0; i < header.Length; i++)
            if (packet[i] != header[i]) return false;
        return true;
    }
}
