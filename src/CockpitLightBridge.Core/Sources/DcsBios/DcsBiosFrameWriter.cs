namespace CockpitLightBridge.Core.Sources.DcsBios;

/// <summary>
/// Builds DCS-BIOS export frames. Used by the sim emulator and the tests to produce the
/// same byte stream DCS-BIOS sends, so the receive path can be checked without DCS.
/// </summary>
public static class DcsBiosFrameWriter
{
    /// <summary>
    /// Encodes one update: the sync sequence, a block for each run of consecutive word
    /// addresses, then the end-of-update counter at 0xFFFE.
    /// </summary>
    public static byte[] BuildFrame(IEnumerable<KeyValuePair<ushort, ushort>> writes, byte updateCounter)
    {
        var sorted = writes
            .Where(w => w.Key != DcsBiosProtocolParser.EndOfUpdateAddress)
            .Select(w => new KeyValuePair<ushort, ushort>((ushort)(w.Key & 0xFFFE), w.Value))
            .GroupBy(w => w.Key).Select(g => g.Last())
            .OrderBy(w => w.Key)
            .ToList();

        var output = new List<byte>(8 + sorted.Count * 6) { 0x55, 0x55, 0x55, 0x55 };

        var i = 0;
        while (i < sorted.Count)
        {
            var start = i;
            while (i + 1 < sorted.Count && sorted[i + 1].Key == sorted[i].Key + 2) i++;
            var words = sorted.GetRange(start, i - start + 1);
            AppendBlock(output, sorted[start].Key, words.Select(w => w.Value));
            i++;
        }

        AppendBlock(output, DcsBiosProtocolParser.EndOfUpdateAddress, new ushort[] { updateCounter });
        return output.ToArray();
    }

    /// <summary>Encodes a string as DCS-BIOS words (two chars per word, low byte first, null padded).</summary>
    public static IEnumerable<KeyValuePair<ushort, ushort>> EncodeString(ushort address, string value, int maxLength)
    {
        var bytes = new byte[maxLength + (maxLength & 1)];
        var text = System.Text.Encoding.Latin1.GetBytes(value);
        Array.Copy(text, bytes, Math.Min(text.Length, maxLength));
        for (var i = 0; i < bytes.Length; i += 2)
        {
            yield return new((ushort)(address + i), (ushort)(bytes[i] | (bytes[i + 1] << 8)));
        }
    }

    private static void AppendBlock(List<byte> output, ushort address, IEnumerable<ushort> words)
    {
        var data = words.ToArray();
        var length = (ushort)(data.Length * 2);
        output.Add((byte)address); output.Add((byte)(address >> 8));
        output.Add((byte)length); output.Add((byte)(length >> 8));
        foreach (var w in data) { output.Add((byte)w); output.Add((byte)(w >> 8)); }
    }
}
