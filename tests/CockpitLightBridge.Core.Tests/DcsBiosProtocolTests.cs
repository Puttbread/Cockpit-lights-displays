using CockpitLightBridge.Core.Sources.DcsBios;

namespace CockpitLightBridge.Core.Tests;

public class DcsBiosProtocolTests
{
    [Fact]
    public void Parses_aircraft_name_from_a_real_DCS_BIOS_capture()
    {
        // The first 32 bytes of a frame captured from DCS (from the DCS-BIOS repository's
        // Programs/tools/dcsbios_data.json): sync, a write to 0x0000 of 24 bytes = "A-10C_2\0" + padding.
        var bytes = Convert.FromHexString("5555555500001800412D3130435F320020202020202020202020202020202020");
        var memory = new DcsBiosMemory();
        var parser = new DcsBiosProtocolParser();
        parser.Write += memory.Write;

        parser.Process(bytes);

        Assert.Equal("A-10C_2", memory.ReadString(0x0000, 24));
    }

    [Fact]
    public void Frame_writer_output_round_trips_through_the_parser()
    {
        var writes = new Dictionary<ushort, ushort> { [0x5000] = 0x0003, [0x5002] = 0xABCD, [0x6000] = 0x1234 };
        var frame = DcsBiosFrameWriter.BuildFrame(writes, updateCounter: 7);

        var received = new List<(ushort, ushort)>();
        var completes = 0;
        var parser = new DcsBiosProtocolParser();
        parser.Write += (a, v) => received.Add((a, v));
        parser.UpdateComplete += () => completes++;
        parser.Process(frame);

        Assert.Equal(new[] { ((ushort)0x5000, (ushort)0x0003), ((ushort)0x5002, (ushort)0xABCD), ((ushort)0x6000, (ushort)0x1234), ((ushort)0xFFFE, (ushort)7) }, received);
        Assert.Equal(1, completes);
    }

    [Fact]
    public void Parser_ignores_data_until_sync_and_resynchronises_after_a_truncated_frame()
    {
        var memory = new DcsBiosMemory();
        var parser = new DcsBiosProtocolParser();
        parser.Write += memory.Write;

        parser.Process(new byte[] { 0x00, 0x50, 0x02, 0x00, 0xFF, 0xFF }); // no sync yet: ignored
        Assert.Equal(0, memory.ReadWord(0x5000));

        var frame = DcsBiosFrameWriter.BuildFrame(new Dictionary<ushort, ushort> { [0x5000] = 1, [0x5002] = 2 }, 1);
        parser.Process(frame.AsSpan(0, frame.Length - 5)); // lost the end of a packet
        parser.Process(DcsBiosFrameWriter.BuildFrame(new Dictionary<ushort, ushort> { [0x5000] = 9 }, 2));

        Assert.Equal(9, memory.ReadWord(0x5000));
    }

    [Fact]
    public void Memory_reads_masked_integers_and_strings()
    {
        var memory = new DcsBiosMemory();
        memory.Write(0x5000, 0b1010_0000);
        Assert.Equal(1, memory.ReadInteger(0x5000, 0x0020, 5));
        Assert.Equal(0, memory.ReadInteger(0x5000, 0x0040, 6));
        Assert.Equal(1, memory.ReadInteger(0x5000, 0x0080, 7));

        foreach (var (a, v) in DcsBiosFrameWriter.EncodeString(0x100, "F-16C_50", 24)) memory.Write(a, v);
        Assert.Equal("F-16C_50", memory.ReadString(0x100, 24));
    }
}
