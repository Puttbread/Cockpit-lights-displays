using CockpitLightBridge.Core.Hardware.Protocol;

namespace CockpitLightBridge.Firmware.Tests;

/// <summary>
/// End-to-end tests of the board firmware: the compiled Nano firmware runs in an AVR
/// simulator, receives packets built by the app's protocol code, and drives simulated DM13A
/// chips whose output on-times are measured.
/// </summary>
public class FirmwareTests
{
    private static BoardConfig Config(params byte[] chipsPerPort) =>
        new(BoardFlags.None, FailsafeMs: 0, ClockKHz: 2000, chipsPerPort);

    /// <summary>Expected on-fraction for a brightness, using the same rounding as the firmware.</summary>
    private static double ExpectedDuty(byte brightness, int bcmBits)
    {
        if (brightness == 0) return 0;
        var max = (1 << bcmBits) - 1;
        var q = Math.Max(1, (brightness * max + 127) / 255);
        return (double)q / max;
    }

    /// <summary>Within 2%: BCM plane timing has a few microseconds of jitter, invisible to the eye.</summary>
    private static void AssertDuty(double expected, double actual, string what = "") =>
        Assert.True(Math.Abs(expected - actual) < 0.02, $"{what} expected {expected:0.000}, got {actual:0.000}");

    private static void Settle(SimulatedBoard board, double ms = 100)
    {
        board.Run(30);     // let the last values take effect
        board.ResetStats();
        board.Run(ms);
    }

    [SkippableFact]
    public void Answers_hello_with_its_info()
    {
        using var board = new SimulatedBoard();
        board.Run(20);

        var info = BoardProtocol.ParseInfo(board.Request(BoardProtocol.Hello(), MessageType.Info)!)!;

        Assert.Equal(1, info.ProtocolVersion);
        Assert.Equal(BoardMcu.ATmega328P, info.Mcu);
        Assert.Equal(4, info.MaxPorts);
        Assert.Equal(16, info.MaxChips);
        Assert.Equal(new byte[] { 1 }, info.ChipsPerPort);  // factory default
        Assert.InRange(info.BcmBits, 6, 8);
        Assert.True(info.RefreshHz >= 150, $"refresh {info.RefreshHz} Hz");
    }

    [SkippableFact]
    public void Starts_with_all_outputs_off_and_enabled()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.Run(10);
        board.ResetStats();
        board.Run(50);

        Assert.True(board.OutputsEnabled);
        Assert.All(board.Duty(0), d => Assert.Equal(0, d));
    }

    [SkippableFact]
    public void Brightness_reaches_the_right_output_on_each_port_and_chip()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.SetChain(1, 2);
        board.SetChain(2, 0);
        var info = board.Configure(Config(1, 2));
        Assert.Equal(new byte[] { 1, 2 }, info.ChipsPerPort);

        // Board output numbering: port 1 chip 0 = 0-15, port 2 chip 0 = 16-31, port 2 chip 1 = 32-47.
        var values = new byte[48];
        values[0] = 255;    // port 1, output 0
        values[1] = 128;    // port 1, output 1
        values[15] = 32;    // port 1, output 15
        values[16] = 64;    // port 2, chip 0, output 0
        values[32 + 3] = 255; // port 2, chip 1, output 3
        values[47] = 10;    // port 2, chip 1, output 15 (very dim: must not round to off)
        board.Send(BoardProtocol.SetOutputs(0, values));
        Settle(board, 150);

        var port1 = board.Duty(0);
        var port2 = board.Duty(1);
        Assert.Equal(16, port1.Length);
        Assert.Equal(32, port2.Length);
        for (var i = 0; i < 16; i++) AssertDuty(ExpectedDuty(values[i], info.BcmBits), port1[i]);
        for (var i = 0; i < 32; i++) AssertDuty(ExpectedDuty(values[16 + i], info.BcmBits), port2[i]);
        Assert.True(port2[31] > 0, "a dim but non-zero output must stay on");
    }

    [SkippableFact]
    public void Partial_updates_change_only_the_given_range()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        var info = board.Configure(Config(1));

        board.Send(BoardProtocol.SetOutputs(0, Enumerable.Repeat((byte)255, 16).ToArray()));
        board.Send(BoardProtocol.SetOutputs(4, new byte[] { 0, 0, 100 }));
        Settle(board);

        var duty = board.Duty(0);
        AssertDuty(1, duty[3]);
        AssertDuty(0, duty[4]);
        AssertDuty(0, duty[5]);
        AssertDuty(ExpectedDuty(100, info.BcmBits), duty[6]);
        AssertDuty(1, duty[7]);
    }

    [SkippableFact]
    public void Reverse_order_flag_swaps_output_numbering_within_a_chip()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 2);
        board.Configure(Config(2) with { Flags = BoardFlags.ReverseOutputOrder });

        var values = new byte[32];
        values[0] = 255;
        values[16 + 2] = 255;
        board.Send(BoardProtocol.SetOutputs(0, values));
        Settle(board);

        var duty = board.Duty(0);
        AssertDuty(1, duty[15]);       // chip 0: output 0 now lands on OUT15
        AssertDuty(1, duty[16 + 13]);  // chip 1: output 2 lands on OUT13
        Assert.Equal(2, duty.Count(d => d > 0.5));
    }

    [SkippableFact]
    public void Four_ports_with_sixteen_chips_all_update()
    {
        using var board = new SimulatedBoard();
        for (var p = 0; p < 4; p++) board.SetChain(p, 4);
        var info = board.Configure(Config(4, 4, 4, 4));
        Assert.True(info.RefreshHz >= 150, $"refresh {info.RefreshHz} Hz");
        Assert.True(info.BcmBits >= 4, $"{info.BcmBits} bits");

        // A different brightness ramp on every output.
        var values = Enumerable.Range(0, 256).Select(i => (byte)((i * 37) % 256)).ToArray();
        board.Send(BoardProtocol.SetOutputs(0, values));
        Settle(board, 150);

        for (var p = 0; p < 4; p++)
        {
            var duty = board.Duty(p);
            for (var i = 0; i < 64; i++)
                AssertDuty(ExpectedDuty(values[p * 64 + i], info.BcmBits), duty[i], $"port {p + 1} output {i}:");
        }
    }

    [SkippableFact]
    public void Keeps_up_with_full_frames_at_60_per_second()
    {
        using var board = new SimulatedBoard();
        for (var p = 0; p < 4; p++) board.SetChain(p, 4);
        var info = board.Configure(Config(4, 4, 4, 4));

        var values = new byte[256];
        for (var frame = 0; frame < 30; frame++)
        {
            for (var i = 0; i < 256; i++) values[i] = (byte)((i + frame * 11) % 256);
            board.Send(BoardProtocol.SetOutputs(0, values));
            board.Run(1000.0 / 60);
        }
        Settle(board);

        var errors = board.Received.Where(p => p.Type == MessageType.Error).Select(BoardProtocol.ParseText).ToList();
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        for (var p = 0; p < 4; p++)
        {
            var duty = board.Duty(p);
            for (var i = 0; i < 64; i++)
                AssertDuty(ExpectedDuty(values[p * 64 + i], info.BcmBits), duty[i], $"port {p + 1} output {i}:");
        }
    }

    [SkippableFact]
    public void Failsafe_turns_everything_off_when_the_PC_goes_quiet()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.Configure(Config(1) with { FailsafeMs = 200 });

        board.Send(BoardProtocol.SetOutputs(0, Enumerable.Repeat((byte)255, 16).ToArray()));
        for (var i = 0; i < 4; i++)
        {
            board.Run(100);
            board.Send(BoardProtocol.KeepAlive());  // keepalives keep it on
        }
        Settle(board, 50);
        Assert.All(board.Duty(0), d => AssertDuty(1, d));

        board.Run(300);  // no keepalive for longer than the failsafe time
        board.ResetStats();
        board.Run(50);
        Assert.All(board.Duty(0), d => Assert.Equal(0, d));

        board.Send(BoardProtocol.SetOutputs(0, new byte[] { 255 }));  // back on with new data
        Settle(board, 50);
        AssertDuty(1, board.Duty(0)[0]);
    }

    [SkippableFact]
    public void Lamp_test_lights_everything_then_restores()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.SetChain(1, 1);
        board.Configure(Config(1, 1));
        board.Send(BoardProtocol.SetOutputs(0, new byte[] { 255 }));

        board.Send(BoardProtocol.LampTest(200, 255));
        board.Run(20);
        board.ResetStats();
        board.Run(100);
        Assert.All(board.Duty(0).Concat(board.Duty(1)), d => AssertDuty(1, d));

        board.Run(150);
        board.ResetStats();
        board.Run(50);
        var duty = board.Duty(0);
        AssertDuty(1, duty[0]);
        Assert.All(duty.Skip(1).Concat(board.Duty(1)), d => Assert.Equal(0, d));
    }

    [SkippableFact]
    public void Chain_check_counts_chips_on_each_port()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 3, returnWired: true);
        board.SetChain(1, 2, returnWired: false);
        board.SetChain(2, 5, returnWired: true);   // more chips than configured: reported as found
        board.SetChain(3, 1, returnWired: true);
        board.Configure(Config(3, 2, 2, 1));

        var reply = board.Request(BoardProtocol.ChainCheck(), MessageType.ChainStatus, 200);
        var status = BoardProtocol.ParseChainStatus(reply!)!;

        Assert.Equal(new byte[] { 3, BoardProtocol.ChainNotConnected, 5, 1 }, status);
    }

    [SkippableFact]
    public void Outputs_still_correct_after_a_chain_check()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 2, returnWired: true);
        board.Configure(Config(2));
        var values = new byte[32];
        values[5] = 255;
        values[20] = 255;
        board.Send(BoardProtocol.SetOutputs(0, values));
        board.Request(BoardProtocol.ChainCheck(), MessageType.ChainStatus, 200);
        Settle(board);

        var duty = board.Duty(0);
        AssertDuty(1, duty[5]);
        AssertDuty(1, duty[20]);
        Assert.Equal(2, duty.Count(d => d > 0));
    }

    [SkippableFact]
    public void Rejects_corrupt_packets_and_invalid_config()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.Configure(Config(1));

        var frame = BoardProtocol.SetOutputs(0, new byte[] { 255 });
        frame[Array.IndexOf(frame, (byte)0xFF)] ^= 0x40;  // corrupt the brightness byte
        var error = board.Request(frame, MessageType.Error);
        Assert.Equal(1, error!.Payload[0]);

        frame = BoardProtocol.SetOutputs(0, new byte[] { 255 });
        frame[0] = 0x30;  // broken COBS framing: also reported as a bad packet
        error = board.Request(frame, MessageType.Error);
        Assert.Equal(1, error!.Payload[0]);

        error = board.Request(BoardProtocol.Frame((MessageType)0x55), MessageType.Error);
        Assert.Equal(2, error!.Payload[0]);

        var before = board.Received.Count;
        board.Send(BoardProtocol.Config(Config(10, 10)));  // 20 chips: too many
        board.Run(30);
        var replies = board.Received.Skip(before).ToList();
        Assert.Contains(replies, p => p.Type == MessageType.Error && p.Payload[0] == 4);
        var info = BoardProtocol.ParseInfo(replies.Last(p => p.Type == MessageType.Info))!;
        Assert.Equal(new byte[] { 1 }, info.ChipsPerPort);  // kept the old config

        // Still works afterwards.
        board.Send(BoardProtocol.SetOutputs(0, new byte[] { 255 }));
        Settle(board, 50);
        AssertDuty(1, board.Duty(0)[0]);
    }

    [SkippableFact]
    public void Enable_polarity_follows_the_config()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 1);
        board.Configure(Config(1));
        Assert.True(board.OutputsEnabled);  // default: EN active-low, held low

        board.Configure(Config(1) with { Flags = BoardFlags.EnableActiveHigh });
        Assert.False(board.OutputsEnabled); // the harness models active-low chips, so EN is now "high"
    }
}
