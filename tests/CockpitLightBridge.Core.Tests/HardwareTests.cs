using CockpitLightBridge.Core.Hardware;
using CockpitLightBridge.Core.Hardware.Protocol;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Tests;

public class ProtocolTests
{
    [Theory]
    [InlineData("", "01")]
    [InlineData("00", "0101")]
    [InlineData("0000", "010101")]
    [InlineData("1122003344", "031122033344")]
    [InlineData("11223344", "0511223344")]
    public void Cobs_matches_reference_vectors(string data, string encoded)
    {
        Assert.Equal(encoded, Convert.ToHexString(Cobs.Encode(Convert.FromHexString(data))).ToLowerInvariant());
        Assert.Equal(data, Convert.ToHexString(Cobs.Decode(Convert.FromHexString(encoded))!).ToLowerInvariant());
    }

    [Fact]
    public void Cobs_round_trips_long_runs_without_zeros()
    {
        var data = Enumerable.Range(0, 600).Select(i => (byte)(i % 255 + 1)).ToArray();
        var encoded = Cobs.Encode(data);
        Assert.DoesNotContain((byte)0, encoded);
        Assert.Equal(data, Cobs.Decode(encoded));
    }

    [Fact]
    public void Crc_is_ccitt_false() => Assert.Equal(0x29B1, Crc16.Compute("123456789"u8));

    [Fact]
    public void Packets_survive_framing_and_corruption_is_detected()
    {
        var frame = BoardProtocol.SetOutputs(10, new byte[] { 0, 255, 7 });
        Assert.Equal(0, frame[^1]);
        Assert.Equal(1, frame.Count(b => b == 0));

        var reader = new PacketReader();
        var packet = Assert.Single(reader.Feed(frame));
        Assert.Equal(MessageType.SetOutputs, packet.Type);
        Assert.Equal(new byte[] { 10, 0, 0, 255, 7 }, packet.Payload);

        frame[^3] ^= 1;
        Assert.Empty(reader.Feed(frame));
        Assert.Equal(1, reader.CorruptFrames);
    }

    [Fact]
    public void Info_round_trips()
    {
        var info = new BoardInfo(1, 1, 2, BoardMcu.ATmega32U4, 4, 16, BoardFlags.LampTestAtStartup, 3000, 2000, 6, 199, new byte[] { 2, 0, 3 });
        var packet = new BoardPacket(MessageType.Info, BoardProtocol.InfoPayload(info));
        var parsed = BoardProtocol.ParseInfo(packet)!;
        Assert.Equal(info with { ChipsPerPort = parsed.ChipsPerPort }, parsed);
        Assert.Equal(new byte[] { 2, 0, 3 }, parsed.ChipsPerPort);
    }
}

public class HardwareSetupTests
{
    private static HardwareSetup Sample(out ControllerSetup c, out BoardSetup caution, out BoardSetup gear, out BoardSetup backlight)
    {
        var setup = new HardwareSetup();
        c = new ControllerSetup { Name = "Main" };
        caution = new BoardSetup { Name = "Caution panel", Port = 1, Chips = 2 };
        backlight = new BoardSetup { Name = "Backlight", Port = 3, Chips = 1 };
        gear = new BoardSetup { Name = "Gear panel", Port = 1, Chips = 1 };
        c.Boards.AddRange(new[] { caution, backlight, gear });  // gear is after caution on port 1
        setup.Controllers.Add(c);
        return setup;
    }

    [Fact]
    public void Output_numbering_follows_ports_then_chain_order()
    {
        Sample(out var c, out var caution, out var gear, out var backlight);

        Assert.Equal(0, c.FirstOutputOf(caution));
        Assert.Equal(32, c.FirstOutputOf(gear));        // after caution's 2 chips on port 1
        Assert.Equal(48, c.FirstOutputOf(backlight));   // port 3, after port 1's 3 chips
        Assert.Equal(new byte[] { 3, 0, 1 }, c.ChipsPerPort());
        Assert.Equal(64, c.TotalOutputs);
        Assert.Null(c.Validate());
    }

    [Fact]
    public void Validation_catches_too_many_chips()
    {
        var c = new ControllerSetup();
        c.Boards.Add(new BoardSetup { Port = 1, Chips = 10 });
        c.Boards.Add(new BoardSetup { Port = 2, Chips = 7 });
        Assert.Contains("17 chips", c.Validate());
    }

    [Fact]
    public void Setup_and_mappings_save_and_load()
    {
        var dir = Path.Combine(Path.GetTempPath(), "clb-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var setup = Sample(out _, out var caution, out _, out _);
            caution.GetOrAddOutput(3).TrimPercent = 40;
            caution.GetOrAddOutput(3).Color = LightColor.Green;
            setup.Save(Path.Combine(dir, "hardware.json"));
            var loaded = HardwareSetup.Load(Path.Combine(dir, "hardware.json"));
            Assert.Equal(40, loaded.FindBoard(caution.Id)!.Value.Board.FindOutput(3)!.TrimPercent);
            Assert.Equal(LightColor.Green, loaded.FindBoard(caution.Id)!.Value.Board.FindOutput(3)!.Color);

            var store = new MappingStore(Path.Combine(dir, "mappings"));
            var profile = store.Load("DCS", "AH-64D_BLK_II");
            Assert.Empty(profile.Mappings);
            profile.Mappings.Add(new LightMapping { LightId = "MASTER_CAUTION", BoardId = caution.Id, Output = 3, Blink = BlinkMode.Fast });
            store.Save(profile);
            var reloaded = store.Load("DCS", "AH-64D_BLK_II");
            Assert.Equal(BlinkMode.Fast, Assert.Single(reloaded.Mappings).Blink);
            Assert.Empty(store.Load("X-Plane", "AH-64D_BLK_II").Mappings);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}

public class OutputEngineTests
{
    private static (HardwareSetup Setup, ControllerSetup Controller, BoardSetup Board) OneBoard(int chips = 1)
    {
        var setup = new HardwareSetup { Gamma = 1 };  // linear, to keep the numbers simple
        var c = new ControllerSetup();
        var b = new BoardSetup { Chips = chips };
        c.Boards.Add(b);
        setup.Controllers.Add(c);
        return (setup, c, b);
    }

    private static LightSet Lights(params (string Id, double Value)[] values)
    {
        var set = new LightSet("test", values.Select(v => new LightDefinition(v.Id, v.Id, "c", LightColor.Amber, 1, "")).ToList());
        for (var i = 0; i < values.Length; i++) set.SetRawValue(i, values[i].Value);
        return set;
    }

    [Fact]
    public void Mapped_lights_drive_their_outputs_with_trim_and_master_brightness()
    {
        var (setup, c, b) = OneBoard();
        b.GetOrAddOutput(5).TrimPercent = 50;
        setup.MasterBrightnessPercent = 80;
        var profile = new MappingProfile();
        profile.Mappings.Add(new LightMapping { LightId = "A", BoardId = b.Id, Output = 0 });
        profile.Mappings.Add(new LightMapping { LightId = "B", BoardId = b.Id, Output = 5 });
        profile.Mappings.Add(new LightMapping { LightId = "OFF", BoardId = b.Id, Output = 6 });

        var values = new OutputEngine().Compute(Lights(("A", 1), ("B", 1), ("OFF", 0)), profile, setup, 0)[c.Id];

        Assert.Equal(16, values.Length);
        Assert.Equal(204, values[0]);   // 255 × 0.8
        Assert.Equal(102, values[5]);   // 255 × 0.5 × 0.8
        Assert.Equal(0, values[6]);
        Assert.Equal(0, values[1]);     // unmapped
    }

    [Fact]
    public void Invert_blink_dim_with_and_intensity()
    {
        var (setup, c, b) = OneBoard();
        var profile = new MappingProfile();
        profile.Mappings.Add(new LightMapping { LightId = "GEAR_DOWN", BoardId = b.Id, Output = 0, Invert = true });
        profile.Mappings.Add(new LightMapping { LightId = "WARN", BoardId = b.Id, Output = 1, Blink = BlinkMode.Slow });
        profile.Mappings.Add(new LightMapping { LightId = "BACKLIGHT", BoardId = b.Id, Output = 2, DimWithLightId = "DIMMER" });
        profile.Mappings.Add(new LightMapping { LightId = "WARN", BoardId = b.Id, Output = 3, IntensityPercent = 20 });
        var lights = Lights(("GEAR_DOWN", 1), ("WARN", 1), ("BACKLIGHT", 1), ("DIMMER", 0.25));
        var engine = new OutputEngine();

        var on = engine.Compute(lights, profile, setup, 0.1)[c.Id];
        var off = engine.Compute(lights, profile, setup, 0.6)[c.Id];

        Assert.Equal(0, on[0]);                  // gear is down, so the inverted lamp is off
        Assert.Equal(255, on[1]);                // blink on phase
        Assert.Equal(0, off[1]);                 // blink off phase
        Assert.Equal(64, on[2]);                 // 255 × 0.25
        Assert.Equal(51, on[3]);                 // 255 × 0.2
    }

    [Fact]
    public void Brightest_light_wins_when_several_share_an_output_and_gamma_is_applied()
    {
        var (setup, c, b) = OneBoard();
        setup.Gamma = 2.2;
        var profile = new MappingProfile();
        profile.Mappings.Add(new LightMapping { LightId = "A", BoardId = b.Id, Output = 0 });
        profile.Mappings.Add(new LightMapping { LightId = "B", BoardId = b.Id, Output = 0 });

        var values = new OutputEngine().Compute(Lights(("A", 0.5), ("B", 0.2)), profile, setup, 0)[c.Id];

        Assert.Equal(OutputEngine.ToByte(0.5, 2.2), values[0]);
        Assert.Equal(55, OutputEngine.ToByte(0.5, 2.2));  // half perceived brightness ≈ 22% duty
        Assert.Equal(1, OutputEngine.ToByte(0.001, 2.2)); // never rounds a lit LED to off
    }

    [Fact]
    public void Mappings_to_missing_boards_lights_or_outputs_are_ignored()
    {
        var (setup, c, b) = OneBoard();
        var profile = new MappingProfile();
        profile.Mappings.Add(new LightMapping { LightId = "A", BoardId = "gone", Output = 0 });
        profile.Mappings.Add(new LightMapping { LightId = "missing", BoardId = b.Id, Output = 0 });
        profile.Mappings.Add(new LightMapping { LightId = "A", BoardId = b.Id, Output = 16 });

        Assert.All(new OutputEngine().Compute(Lights(("A", 1)), profile, setup, 0)[c.Id], v => Assert.Equal(0, v));
    }

    [Fact]
    public void Test_patterns_override_the_simulator()
    {
        var (setup, c, b) = OneBoard(chips: 2);
        b.GetOrAddOutput(1).TrimPercent = 50;
        var engine = new OutputEngine { Test = TestPattern.AllOn };
        var all = engine.Compute(null, null, setup, 0)[c.Id];
        Assert.Equal(255, all[0]);
        Assert.Equal(128, all[1]);   // the lamp test respects trims

        engine.Test = TestPattern.Single;
        engine.TestOutput = new OutputAddress(b.Id, 20);
        var single = engine.Compute(null, null, setup, 0)[c.Id];
        Assert.Equal(255, single[20]);
        Assert.Equal(1, single.Count(v => v > 0));

        engine.Test = TestPattern.Walk;
        engine.WalkStepSeconds = 0.5;
        var walk = engine.Compute(null, null, setup, 1.6)[c.Id];
        Assert.Equal(255, walk[3]);
        Assert.Equal(new OutputAddress(b.Id, 3), engine.WalkCurrent);
    }
}

public class ConnectionTests
{
    [Fact]
    public void Diff_frames_cover_exactly_the_changed_outputs()
    {
        var before = new byte[64];
        var after = (byte[])before.Clone();
        after[3] = 10; after[5] = 20;   // close together: one packet
        after[40] = 30;                  // far away: its own packet

        var frames = ControllerConnection.DiffFrames(before, after);

        Assert.Equal(2, frames.Count);
        var board = new VirtualBoard();
        foreach (var f in frames) board.Receive(f);
        Assert.Equal(after, board.Outputs.Take(64).ToArray());
        Assert.Empty(ControllerConnection.DiffFrames(after, after));
    }

    [Fact]
    public void Connection_configures_the_board_and_streams_outputs()
    {
        var board = new VirtualBoard { PhysicalChips = new byte[] { 2, 1 } };
        var config = new BoardConfig(BoardFlags.LampTestAtStartup, 3000, 2000, new byte[] { 2, 1 });
        using var connection = new ControllerConnection("test", () => new VirtualBoardTransport(board), config);
        connection.Start();

        Assert.True(TestPaths.WaitUntil(() => connection.State == ConnectionState.Connected), connection.StatusMessage);
        Assert.True(TestPaths.WaitUntil(() => board.ConfigsReceived == 1));
        Assert.Equal(new byte[] { 2, 1 }, board.Config.ChipsPerPort);

        var values = new byte[48];
        values[7] = 200;
        values[47] = 9;
        connection.SetOutputs(values);
        Assert.True(TestPaths.WaitUntil(() => board.Outputs[7] == 200 && board.Outputs[47] == 9));

        values[7] = 0;
        connection.SetOutputs(values);
        Assert.True(TestPaths.WaitUntil(() => board.Outputs[7] == 0));

        connection.RequestChainCheck();
        Assert.True(TestPaths.WaitUntil(() => connection.ChainStatus is not null));
        Assert.Equal(new byte[] { 2, 1 }, connection.ChainStatus);

        connection.SetConfig(config with { ChipsPerPort = new byte[] { 1 } });
        Assert.True(TestPaths.WaitUntil(() => board.ConfigsReceived == 2));
        Assert.True(TestPaths.WaitUntil(() => connection.Info?.ChipsPerPort.SequenceEqual(new byte[] { 1 }) == true));
    }

    [Fact]
    public void Connection_reports_a_missing_serial_port_and_keeps_retrying()
    {
        using var connection = new ControllerConnection("test", () => new SerialBoardTransport("COM_DOES_NOT_EXIST_99"),
            new BoardConfig(BoardFlags.None, 3000, 2000, new byte[] { 1 }));
        connection.Start();
        Assert.True(TestPaths.WaitUntil(() => connection.State == ConnectionState.Error), connection.StatusMessage);
    }

    [Fact]
    public void Output_manager_drives_a_virtual_board_from_simulator_lights()
    {
        var setup = new HardwareSetup { Gamma = 1 };
        var controller = new ControllerSetup { PortName = HardwareSetup.VirtualPort };
        var board = new BoardSetup { Name = "Caution", Chips = 1 };
        controller.Boards.Add(board);
        setup.Controllers.Add(controller);
        var profile = new MappingProfile();
        profile.Mappings.Add(new LightMapping { LightId = "MASTER_CAUTION", BoardId = board.Id, Output = 4 });
        var lights = new LightSet("jet", new[] { new LightDefinition("MASTER_CAUTION", "MC", "c", LightColor.Amber, 1, "") });
        lights.SetRawValue(0, 1);

        using var manager = new OutputManager(setup);
        manager.Start();
        Assert.True(TestPaths.WaitUntil(() =>
        {
            manager.Update(lights, profile, 0);
            return manager.GetVirtualBoard(controller.Id)?.Outputs[4] == 255;
        }));
        Assert.Equal(255, manager.GetValue(board.Id, 4));
        Assert.Equal(ConnectionState.Connected, manager.GetConnection(controller.Id)!.State);
    }
}
