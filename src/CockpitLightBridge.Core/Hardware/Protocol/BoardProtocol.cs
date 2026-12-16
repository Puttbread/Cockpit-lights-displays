using System.Buffers.Binary;
using System.Text;

namespace CockpitLightBridge.Core.Hardware.Protocol;

/// <summary>Message types of the board protocol. See docs/protocol.md.</summary>
public enum MessageType : byte
{
    Hello = 0x01,
    Config = 0x02,
    SetOutputs = 0x10,
    KeepAlive = 0x11,
    ChainCheck = 0x12,
    LampTest = 0x13,

    Info = 0x81,
    ChainStatus = 0x82,
    Error = 0x83,
    Text = 0x84,
}

[Flags]
public enum BoardFlags : byte
{
    None = 0,
    EnableActiveHigh = 1,
    ReverseOutputOrder = 2,
    LampTestAtStartup = 4,
}

public enum BoardMcu : byte
{
    Unknown = 0,
    ATmega328P = 1,
    ATmega32U4 = 2,
}

public sealed record BoardPacket(MessageType Type, byte[] Payload);

/// <summary>Settings sent to the board with CONFIG.</summary>
public sealed record BoardConfig(BoardFlags Flags, ushort FailsafeMs, ushort ClockKHz, IReadOnlyList<byte> ChipsPerPort)
{
    public int TotalOutputs => ChipsPerPort.Sum(c => c) * 16;
}

/// <summary>The board's INFO reply.</summary>
public sealed record BoardInfo(
    byte ProtocolVersion,
    byte FirmwareMajor,
    byte FirmwareMinor,
    BoardMcu Mcu,
    byte MaxPorts,
    byte MaxChips,
    BoardFlags Flags,
    ushort FailsafeMs,
    ushort ClockKHz,
    byte BcmBits,
    ushort RefreshHz,
    IReadOnlyList<byte> ChipsPerPort)
{
    public string Describe() =>
        $"{McuName} firmware {FirmwareMajor}.{FirmwareMinor}, ports {string.Join("/", ChipsPerPort)} chips, " +
        $"{1 << BcmBits} brightness levels at {RefreshHz} Hz, clock {ClockKHz} kHz";

    public string McuName => Mcu switch
    {
        BoardMcu.ATmega328P => "Nano (ATmega328P)",
        BoardMcu.ATmega32U4 => "Leonardo (ATmega32U4)",
        _ => "Unknown board",
    };
}

public static class BoardProtocol
{
    public const byte Version = 1;
    public const int MaxPayload = 296;
    public const int MaxPorts = 4;
    public const byte ChainNotConnected = 0xFE;
    public const byte ChainNoData = 0xFF;

    /// <summary>Builds a complete frame ready to write: COBS(type | payload | crc) + 0x00.</summary>
    public static byte[] Frame(MessageType type, ReadOnlySpan<byte> payload = default)
    {
        if (payload.Length > MaxPayload) throw new ArgumentException($"Payload over {MaxPayload} bytes.", nameof(payload));
        var raw = new byte[1 + payload.Length + 2];
        raw[0] = (byte)type;
        payload.CopyTo(raw.AsSpan(1));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(1 + payload.Length), Crc16.Compute(raw.AsSpan(0, 1 + payload.Length)));
        var encoded = Cobs.Encode(raw);
        var frame = new byte[encoded.Length + 1];
        encoded.CopyTo(frame, 0);
        return frame;
    }

    /// <summary>Decodes one frame body (between delimiters). Returns null for a corrupt frame.</summary>
    public static BoardPacket? Parse(ReadOnlySpan<byte> encoded)
    {
        var raw = Cobs.Decode(encoded);
        if (raw is null || raw.Length < 3) return null;
        var body = raw.AsSpan(0, raw.Length - 2);
        var crc = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(raw.Length - 2));
        if (crc != Crc16.Compute(body)) return null;
        return new BoardPacket((MessageType)raw[0], body[1..].ToArray());
    }

    public static byte[] Hello() => Frame(MessageType.Hello);
    public static byte[] KeepAlive() => Frame(MessageType.KeepAlive);
    public static byte[] ChainCheck() => Frame(MessageType.ChainCheck);

    public static byte[] Config(BoardConfig config)
    {
        if (config.ChipsPerPort.Count is < 1 or > MaxPorts) throw new ArgumentException($"1 to {MaxPorts} ports.", nameof(config));
        var p = new byte[6 + config.ChipsPerPort.Count];
        p[0] = (byte)config.Flags;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(1), config.FailsafeMs);
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(3), config.ClockKHz);
        p[5] = (byte)config.ChipsPerPort.Count;
        for (var i = 0; i < config.ChipsPerPort.Count; i++) p[6 + i] = config.ChipsPerPort[i];
        return Frame(MessageType.Config, p);
    }

    public static byte[] SetOutputs(int start, ReadOnlySpan<byte> values)
    {
        var p = new byte[2 + values.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)start);
        values.CopyTo(p.AsSpan(2));
        return Frame(MessageType.SetOutputs, p);
    }

    public static byte[] LampTest(int durationMs, byte brightness)
    {
        var p = new byte[3];
        BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)Math.Clamp(durationMs, 0, ushort.MaxValue));
        p[2] = brightness;
        return Frame(MessageType.LampTest, p);
    }

    public static BoardInfo? ParseInfo(BoardPacket packet)
    {
        var p = packet.Payload;
        if (packet.Type != MessageType.Info || p.Length < 15) return null;
        var ports = p[14];
        if (p.Length < 15 + ports) return null;
        return new BoardInfo(
            ProtocolVersion: p[0], FirmwareMajor: p[1], FirmwareMinor: p[2], Mcu: (BoardMcu)p[3],
            MaxPorts: p[4], MaxChips: p[5], Flags: (BoardFlags)p[6],
            FailsafeMs: BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(7)),
            ClockKHz: BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(9)),
            BcmBits: p[11],
            RefreshHz: BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(12)),
            ChipsPerPort: p.AsSpan(15, ports).ToArray());
    }

    /// <summary>Builds an INFO payload (used by the virtual board and tests).</summary>
    public static byte[] InfoPayload(BoardInfo info)
    {
        var p = new byte[15 + info.ChipsPerPort.Count];
        p[0] = info.ProtocolVersion; p[1] = info.FirmwareMajor; p[2] = info.FirmwareMinor; p[3] = (byte)info.Mcu;
        p[4] = info.MaxPorts; p[5] = info.MaxChips; p[6] = (byte)info.Flags;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(7), info.FailsafeMs);
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(9), info.ClockKHz);
        p[11] = info.BcmBits;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(12), info.RefreshHz);
        p[14] = (byte)info.ChipsPerPort.Count;
        for (var i = 0; i < info.ChipsPerPort.Count; i++) p[15 + i] = info.ChipsPerPort[i];
        return p;
    }

    /// <summary>Chips found per port (see <see cref="ChainNotConnected"/>, <see cref="ChainNoData"/>).</summary>
    public static IReadOnlyList<byte>? ParseChainStatus(BoardPacket packet)
    {
        var p = packet.Payload;
        if (packet.Type != MessageType.ChainStatus || p.Length < 1 || p.Length < 1 + p[0]) return null;
        return p.AsSpan(1, p[0]).ToArray();
    }

    public static string ParseText(BoardPacket packet) =>
        packet.Type == MessageType.Error && packet.Payload.Length > 0
            ? $"error {packet.Payload[0]}: {Encoding.ASCII.GetString(packet.Payload, 1, packet.Payload.Length - 1)}"
            : Encoding.ASCII.GetString(packet.Payload);
}

/// <summary>Splits an incoming byte stream into packets at 0x00 delimiters.</summary>
public sealed class PacketReader
{
    private readonly List<byte> _buffer = new();
    private const int MaxEncoded = BoardProtocol.MaxPayload + 16;

    /// <summary>Number of corrupt frames seen (bad COBS or CRC).</summary>
    public int CorruptFrames { get; private set; }

    public IEnumerable<BoardPacket> Feed(ReadOnlySpan<byte> data)
    {
        var packets = new List<BoardPacket>();
        foreach (var b in data)
        {
            if (b != 0)
            {
                if (_buffer.Count < MaxEncoded) _buffer.Add(b);
                continue;
            }
            if (_buffer.Count > 0)
            {
                var packet = BoardProtocol.Parse(_buffer.ToArray());
                if (packet is null) CorruptFrames++;
                else packets.Add(packet);
                _buffer.Clear();
            }
        }
        return packets;
    }
}
