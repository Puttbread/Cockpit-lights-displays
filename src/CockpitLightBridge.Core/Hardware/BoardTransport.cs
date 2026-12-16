using System.Collections.Concurrent;
using System.IO.Ports;
using CockpitLightBridge.Core.Hardware.Protocol;

namespace CockpitLightBridge.Core.Hardware;

/// <summary>A byte pipe to a controller board.</summary>
public interface IBoardTransport : IDisposable
{
    string Name { get; }
    void Open();
    /// <summary>Reads available bytes, waiting briefly; returns 0 if none arrived.</summary>
    int Read(byte[] buffer);
    void Write(byte[] data);
}

/// <summary>A real board on a USB serial (COM) port.</summary>
public sealed class SerialBoardTransport : IBoardTransport
{
    public const int BaudRate = 250000;
    private readonly SerialPort _port;

    public SerialBoardTransport(string portName)
    {
        _port = new SerialPort(portName, BaudRate)
        {
            ReadTimeout = 50,
            WriteTimeout = 500,
            // The Leonardo's USB serial only sends to the PC while DTR is set. (On a Nano, opening
            // the port with DTR resets the board, so the connection waits for it to boot.)
            DtrEnable = true,
        };
    }

    public string Name => _port.PortName;

    public static string[] AvailablePorts()
    {
        try { return SerialPort.GetPortNames().Distinct().OrderBy(p => p.Length).ThenBy(p => p).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return Array.Empty<string>(); }
    }

    public void Open() => _port.Open();

    public int Read(byte[] buffer)
    {
        try
        {
            return _port.Read(buffer, 0, buffer.Length);
        }
        catch (TimeoutException)
        {
            return 0;
        }
    }

    public void Write(byte[] data) => _port.Write(data, 0, data.Length);

    public void Dispose()
    {
        try
        {
            if (_port.IsOpen) _port.Close();
        }
        catch (IOException)
        {
            // Unplugged: nothing to close.
        }
        _port.Dispose();
    }
}

/// <summary>
/// A board that exists only in software and speaks the same protocol: for trying the app
/// without hardware, and for tests.
/// </summary>
public sealed class VirtualBoard
{
    private readonly PacketReader _reader = new();
    private readonly object _gate = new();

    public BoardConfig Config { get; private set; } = new(BoardFlags.None, 3000, 2000, new byte[] { 1 });
    public byte[] Outputs { get; private set; } = new byte[256];
    public int PacketsReceived { get; private set; }
    public int ConfigsReceived { get; private set; }

    /// <summary>Chips that a chain check finds per port; null = as configured.</summary>
    public byte[]? PhysicalChips { get; set; }

    /// <summary>Feeds bytes from the PC; returns the bytes the board answers with.</summary>
    public byte[] Receive(ReadOnlySpan<byte> data)
    {
        var reply = new List<byte>();
        lock (_gate)
        {
            foreach (var packet in _reader.Feed(data))
            {
                PacketsReceived++;
                reply.AddRange(Handle(packet));
            }
        }
        return reply.ToArray();
    }

    public BoardInfo Info => new(BoardProtocol.Version, 1, 0, BoardMcu.Unknown, BoardProtocol.MaxPorts, 16,
        Config.Flags, Config.FailsafeMs, Config.ClockKHz, 6, 200, Config.ChipsPerPort);

    private byte[] Handle(BoardPacket packet)
    {
        switch (packet.Type)
        {
            case MessageType.Hello:
                return BoardProtocol.Frame(MessageType.Info, BoardProtocol.InfoPayload(Info));

            case MessageType.Config:
            {
                var p = packet.Payload;
                if (p.Length < 6 || p.Length < 6 + p[5] || p[5] is < 1 or > 4 || p.Skip(6).Take(p[5]).Sum(b => b) > 16)
                    return BoardProtocol.Frame(MessageType.Error, new byte[] { 4 })
                        .Concat(BoardProtocol.Frame(MessageType.Info, BoardProtocol.InfoPayload(Info))).ToArray();
                Config = new BoardConfig((BoardFlags)p[0], BitConverter.ToUInt16(p, 1), BitConverter.ToUInt16(p, 3), p.Skip(6).Take(p[5]).ToArray());
                ConfigsReceived++;
                return BoardProtocol.Frame(MessageType.Info, BoardProtocol.InfoPayload(Info));
            }

            case MessageType.SetOutputs when packet.Payload.Length >= 2:
            {
                var start = BitConverter.ToUInt16(packet.Payload, 0);
                var outputs = (byte[])Outputs.Clone();
                for (var i = 2; i < packet.Payload.Length && start + i - 2 < outputs.Length; i++) outputs[start + i - 2] = packet.Payload[i];
                Outputs = outputs;
                return Array.Empty<byte>();
            }

            case MessageType.KeepAlive:
            case MessageType.LampTest:
                return Array.Empty<byte>();

            case MessageType.ChainCheck:
            {
                var chips = PhysicalChips ?? Config.ChipsPerPort.ToArray();
                return BoardProtocol.Frame(MessageType.ChainStatus, new[] { (byte)chips.Length }.Concat(chips).ToArray());
            }

            default:
                return BoardProtocol.Frame(MessageType.Error, new byte[] { 2 });
        }
    }
}

/// <summary>Connects to a <see cref="VirtualBoard"/> in memory.</summary>
public sealed class VirtualBoardTransport : IBoardTransport
{
    private readonly BlockingCollection<byte[]> _incoming = new();
    private byte[] _pending = Array.Empty<byte>();

    public VirtualBoardTransport(VirtualBoard board) => Board = board;

    public VirtualBoard Board { get; }
    public string Name => "virtual board";

    public void Open() { }

    public int Read(byte[] buffer)
    {
        if (_pending.Length == 0)
        {
            if (!_incoming.TryTake(out var next, 50)) return 0;
            _pending = next;
        }
        var n = Math.Min(buffer.Length, _pending.Length);
        Array.Copy(_pending, buffer, n);
        _pending = _pending[n..];
        return n;
    }

    public void Write(byte[] data)
    {
        var reply = Board.Receive(data);
        if (reply.Length > 0) _incoming.Add(reply);
    }

    public void Dispose() => _incoming.Dispose();
}
