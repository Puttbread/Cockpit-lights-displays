using System.Text;

namespace CockpitLightBridge.Core.Sources.DcsBios;

/// <summary>A copy of DCS-BIOS's 64 KiB export address space, filled in by the stream parser.</summary>
public sealed class DcsBiosMemory
{
    private readonly ushort[] _words = new ushort[0x8000];

    public void Write(ushort address, ushort value) => _words[address >> 1] = value;

    public ushort ReadWord(int address) => _words[(address & 0xFFFF) >> 1];

    public int ReadInteger(int address, int mask, int shiftBy) => (ReadWord(address) & mask) >> shiftBy;

    /// <summary>Reads a null-terminated string; DCS-BIOS stores two characters per word, low byte first.</summary>
    public string ReadString(int address, int maxLength)
    {
        var bytes = new byte[maxLength];
        var length = 0;
        for (var i = 0; i < maxLength; i++)
        {
            var word = ReadWord(address + (i & ~1));
            var b = (byte)((i & 1) == 0 ? word & 0xFF : word >> 8);
            if (b == 0) break;
            bytes[length++] = b;
        }
        return Encoding.Latin1.GetString(bytes, 0, length).Trim();
    }

    public void Clear() => Array.Clear(_words);
}
