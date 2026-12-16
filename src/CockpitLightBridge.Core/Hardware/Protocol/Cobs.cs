namespace CockpitLightBridge.Core.Hardware.Protocol;

/// <summary>Consistent Overhead Byte Stuffing: encodes data so it contains no 0x00 bytes.</summary>
public static class Cobs
{
    public static byte[] Encode(ReadOnlySpan<byte> data)
    {
        var output = new byte[data.Length + data.Length / 254 + 2];
        var codeIndex = 0;
        var write = 1;
        byte code = 1;

        foreach (var b in data)
        {
            if (b == 0)
            {
                output[codeIndex] = code;
                codeIndex = write++;
                code = 1;
            }
            else
            {
                output[write++] = b;
                if (++code == 0xFF)
                {
                    output[codeIndex] = code;
                    codeIndex = write++;
                    code = 1;
                }
            }
        }

        output[codeIndex] = code;
        return output[..write];
    }

    /// <summary>Decodes one COBS block (without the 0x00 delimiter). Returns null if malformed.</summary>
    public static byte[]? Decode(ReadOnlySpan<byte> encoded)
    {
        var output = new List<byte>(encoded.Length);
        var i = 0;
        while (i < encoded.Length)
        {
            var code = encoded[i++];
            if (code == 0) return null;
            for (var j = 1; j < code; j++)
            {
                if (i >= encoded.Length) return null;
                var b = encoded[i++];
                if (b == 0) return null;
                output.Add(b);
            }
            if (code != 0xFF && i < encoded.Length) output.Add(0);
        }
        return output.ToArray();
    }
}

/// <summary>CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF).</summary>
public static class Crc16
{
    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data) crc = Update(crc, b);
        return crc;
    }

    public static ushort Update(ushort crc, byte b)
    {
        crc ^= (ushort)(b << 8);
        for (var i = 0; i < 8; i++)
            crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        return crc;
    }
}
