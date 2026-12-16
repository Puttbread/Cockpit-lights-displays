using CockpitLightBridge.Core.Hardware;
using CockpitLightBridge.Core.Hardware.Protocol;

namespace CockpitLightBridge.Firmware.Tests;

/// <summary>Lets the app's <see cref="ControllerConnection"/> talk to the simulated firmware.</summary>
internal sealed class SimulatedBoardTransport : IBoardTransport
{
    private readonly SimulatedBoard _board;

    public SimulatedBoardTransport(SimulatedBoard board) => _board = board;

    public string Name => "simulated Nano";

    public void Open() { }

    public int Read(byte[] buffer)
    {
        lock (_board)
        {
            _board.Run(5);  // simulated time moves on while the app waits for data
            var bytes = _board.TakeRawOutput();
            var n = Math.Min(bytes.Length, buffer.Length);
            Array.Copy(bytes, buffer, n);
            return n;
        }
    }

    public void Write(byte[] data)
    {
        lock (_board) _board.Send(data);
    }

    public void Dispose() { }
}

public class ConnectionToFirmwareTests
{
    [SkippableFact]
    public void App_connection_configures_the_real_firmware_and_drives_its_LEDs()
    {
        using var board = new SimulatedBoard();
        board.SetChain(0, 2, returnWired: true);
        board.SetChain(1, 1, returnWired: true);

        var config = new BoardConfig(BoardFlags.None, 3000, 2000, new byte[] { 2, 1 });
        using var connection = new ControllerConnection("sim", () => new SimulatedBoardTransport(board), config);
        connection.Start();

        Assert.True(Wait(() => connection.State == ConnectionState.Connected && connection.Info?.ChipsPerPort.Count == 2),
            connection.StatusMessage);
        Assert.Equal(BoardMcu.ATmega328P, connection.Info!.Mcu);

        var values = new byte[48];
        values[3] = 255;   // port 1, chip 0, output 3
        values[16 + 9] = 255;  // port 1, chip 1, output 9
        values[32 + 15] = 255; // port 2, chip 0, output 15
        connection.SetOutputs(values);

        connection.RequestChainCheck();
        Assert.True(Wait(() => connection.ChainStatus is not null));
        Assert.Equal(new byte[] { 2, 1 }, connection.ChainStatus);

        Assert.True(Wait(() =>
        {
            lock (board)
            {
                var p1 = board.Duty(0);
                var p2 = board.Duty(1);
                board.ResetStats();
                return p1[3] > 0.9 && p1[16 + 9] > 0.9 && p2[15] > 0.9 && p1.Count(d => d > 0.1) == 2;
            }
        }), "LEDs did not reach the expected state");
        Assert.Equal(0, connection.BoardErrors);
    }

    private static bool Wait(Func<bool> condition, int timeoutMs = 20000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(50);
        }
        return condition();
    }
}
