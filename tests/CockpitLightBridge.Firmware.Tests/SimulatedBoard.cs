using System.Diagnostics;
using System.Globalization;
using CockpitLightBridge.Core.Hardware.Protocol;

namespace CockpitLightBridge.Firmware.Tests;

/// <summary>
/// The firmware running in simavr (see firmware/test/simavr_harness.c), with simulated DM13A
/// chains on its 4 ports. Packets go in through the simulated serial port; the harness reports
/// what the chips' outputs did.
/// </summary>
public sealed class SimulatedBoard : IDisposable
{
    private readonly Process _process;
    private readonly PacketReader _reader = new();

    public SimulatedBoard()
    {
        var harness = Environment.GetEnvironmentVariable("CLB_SIMAVR_HARNESS");
        var elf = Environment.GetEnvironmentVariable("CLB_FIRMWARE_ELF");
        Skip.If(string.IsNullOrEmpty(harness) || string.IsNullOrEmpty(elf),
            "Set CLB_SIMAVR_HARNESS and CLB_FIRMWARE_ELF (firmware/tools/test_firmware.sh does this).");

        _process = Process.Start(new ProcessStartInfo(harness!, $"\"{elf}\"")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        Run(20);  // boot (setup() runs before the serial port is listening)
    }

    /// <summary>Packets the board has sent, oldest first.</summary>
    public List<BoardPacket> Received { get; } = new();

    /// <summary>Raw bytes the board has sent, not yet taken by <see cref="TakeRawOutput"/>.</summary>
    private readonly List<byte> _rawOutput = new();

    public byte[] TakeRawOutput()
    {
        var bytes = _rawOutput.ToArray();
        _rawOutput.Clear();
        return bytes;
    }

    public List<string> Command(string command)
    {
        _process.StandardInput.WriteLine(command);
        _process.StandardInput.Flush();
        var lines = new List<string>();
        while (true)
        {
            var line = _process.StandardOutput.ReadLine() ?? throw new InvalidOperationException("harness exited");
            if (line == "ok") break;
            if (line.StartsWith("uart ", StringComparison.Ordinal))
            {
                var bytes = Convert.FromHexString(line[5..]);
                _rawOutput.AddRange(bytes);
                Received.AddRange(_reader.Feed(bytes));
                continue;
            }
            if (line.StartsWith("error", StringComparison.Ordinal)) throw new InvalidOperationException(line);
            lines.Add(line);
        }
        return lines;
    }

    public void SetChain(int port, int chips, bool returnWired = false)
    {
        Command($"chain {port} {chips}");
        Command($"return {port} {(returnWired ? 1 : 0)}");
    }

    public void Send(byte[] frame) => Command("send " + Convert.ToHexString(frame));

    public void Run(double ms) => Command(string.Create(CultureInfo.InvariantCulture, $"run {ms}"));

    /// <summary>Fraction of time each physical output of a port was on since <see cref="ResetStats"/>.</summary>
    public double[] Duty(int port)
    {
        var parts = Command($"duty {port}").Single().Split(' ');
        return parts.Skip(2).Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
    }

    public void ResetStats() => Command("reset_stats");

    public long Latches(int port) => long.Parse(Command($"latches {port}").Single().Split(' ')[2], CultureInfo.InvariantCulture);

    public bool OutputsEnabled => Command("enabled").Single() == "enabled 1";

    /// <summary>Sends a packet, runs until a reply of the given type arrives (or the timeout), and returns it.</summary>
    public BoardPacket? Request(byte[] frame, MessageType replyType, double timeoutMs = 50)
    {
        var before = Received.Count;
        Send(frame);
        for (double t = 0; t < timeoutMs; t += 5)
        {
            Run(5);
            var reply = Received.Skip(before).FirstOrDefault(p => p.Type == replyType);
            if (reply is not null) return reply;
        }
        return null;
    }

    public BoardInfo Configure(BoardConfig config)
    {
        var reply = Request(BoardProtocol.Config(config), MessageType.Info) ?? throw new InvalidOperationException("no INFO after CONFIG");
        return BoardProtocol.ParseInfo(reply)!;
    }

    public void Dispose()
    {
        if (_process is null) return;
        try
        {
            _process.StandardInput.WriteLine("quit");
            if (!_process.WaitForExit(2000)) _process.Kill();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
        }
        _process.Dispose();
    }
}
