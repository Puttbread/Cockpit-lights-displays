using System.Text.Json;
using System.Text.Json.Serialization;
using CockpitLightBridge.Core.Hardware.Protocol;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Hardware;

/// <summary>
/// The physical LED hardware: controller boards (Nano/Leonardo), the DM13A daughter boards on
/// their ports, and per-output settings. Saved as JSON; independent of the aircraft.
/// </summary>
public sealed class HardwareSetup
{
    public const string VirtualPort = "VIRTUAL";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public List<ControllerSetup> Controllers { get; set; } = new();

    /// <summary>Overall brightness of every LED, 0–100 %.</summary>
    public int MasterBrightnessPercent { get; set; } = 100;

    /// <summary>Brightness curve. 2.2 makes 50 % look like half brightness to the eye.</summary>
    public double Gamma { get; set; } = 2.2;

    public static HardwareSetup Load(string path)
    {
        if (!File.Exists(path)) return new HardwareSetup();
        return JsonSerializer.Deserialize<HardwareSetup>(File.ReadAllText(path), JsonOptions) ?? new HardwareSetup();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }

    public HardwareSetup Clone() => JsonSerializer.Deserialize<HardwareSetup>(JsonSerializer.Serialize(this, JsonOptions), JsonOptions)!;

    public ControllerSetup? FindController(string id) => Controllers.FirstOrDefault(c => c.Id == id);

    public (ControllerSetup Controller, BoardSetup Board)? FindBoard(string boardId)
    {
        foreach (var c in Controllers)
            foreach (var b in c.Boards)
                if (b.Id == boardId) return (c, b);
        return null;
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..8];
}

/// <summary>One controller (an Arduino on a carrier board) on a USB serial port.</summary>
public sealed class ControllerSetup
{
    public string Id { get; set; } = HardwareSetup.NewId();
    public string Name { get; set; } = "Controller";
    /// <summary>"COM5" etc., or <see cref="HardwareSetup.VirtualPort"/> for the built-in virtual board.</summary>
    public string PortName { get; set; } = HardwareSetup.VirtualPort;
    public bool Enabled { get; set; } = true;
    public bool EnableActiveHigh { get; set; }
    public bool ReverseOutputOrder { get; set; }
    public bool LampTestAtStartup { get; set; } = true;
    public int FailsafeMs { get; set; } = 3000;
    public int ClockKHz { get; set; } = 2000;
    public List<BoardSetup> Boards { get; set; } = new();

    /// <summary>Boards on a port (1–4), nearest the controller first.</summary>
    public IEnumerable<BoardSetup> BoardsOnPort(int port) => Boards.Where(b => b.Port == port);

    public int TotalChips => Boards.Sum(b => b.Chips);
    public int TotalOutputs => TotalChips * 16;

    /// <summary>Chip count per port for the CONFIG message (ports up to the last one used).</summary>
    public byte[] ChipsPerPort()
    {
        var lastPort = Boards.Count == 0 ? 1 : Math.Clamp(Boards.Max(b => b.Port), 1, BoardProtocol.MaxPorts);
        return Enumerable.Range(1, lastPort).Select(p => (byte)BoardsOnPort(p).Sum(b => b.Chips)).ToArray();
    }

    public BoardConfig ToBoardConfig()
    {
        var flags = BoardFlags.None;
        if (EnableActiveHigh) flags |= BoardFlags.EnableActiveHigh;
        if (ReverseOutputOrder) flags |= BoardFlags.ReverseOutputOrder;
        if (LampTestAtStartup) flags |= BoardFlags.LampTestAtStartup;
        return new BoardConfig(flags, (ushort)Math.Clamp(FailsafeMs, 0, ushort.MaxValue),
            (ushort)Math.Clamp(ClockKHz, 125, 8000), ChipsPerPort());
    }

    /// <summary>
    /// The controller's output number (as the board numbers them) of a board's first output:
    /// all chips on earlier ports, then the chips of earlier boards on the same port.
    /// </summary>
    public int FirstOutputOf(BoardSetup board)
    {
        var chipsBefore = Boards.Where(b => b.Port < board.Port).Sum(b => b.Chips) +
                          BoardsOnPort(board.Port).TakeWhile(b => b != board).Sum(b => b.Chips);
        return chipsBefore * 16;
    }

    public string? Validate()
    {
        if (Boards.Any(b => b.Port is < 1 or > BoardProtocol.MaxPorts)) return "Boards must be on ports 1–4.";
        if (Boards.Any(b => b.Chips < 1)) return "Every board needs at least 1 chip.";
        if (TotalChips > 16) return $"{TotalChips} chips: a controller can drive at most 16 (256 outputs). Add a second controller.";
        return null;
    }
}

/// <summary>A daughter board: one or more DM13A chips in a chain, on one of the controller's ports.</summary>
public sealed class BoardSetup
{
    public string Id { get; set; } = HardwareSetup.NewId();
    public string Name { get; set; } = "Board";
    /// <summary>Controller port, 1–4.</summary>
    public int Port { get; set; } = 1;
    /// <summary>Number of DM13A chips on the board (16 outputs each).</summary>
    public int Chips { get; set; } = 1;
    public string? Notes { get; set; }
    /// <summary>Settings for outputs that differ from the defaults.</summary>
    public List<OutputSetup> Outputs { get; set; } = new();

    public int OutputCount => Chips * 16;

    public OutputSetup? FindOutput(int index) => Outputs.FirstOrDefault(o => o.Index == index);

    public OutputSetup GetOrAddOutput(int index)
    {
        var o = FindOutput(index);
        if (o is null)
        {
            o = new OutputSetup { Index = index };
            Outputs.Add(o);
        }
        return o;
    }
}

/// <summary>Settings of one physical LED.</summary>
public sealed class OutputSetup
{
    /// <summary>Output on the board, 0 to chips × 16 − 1 (chip 1 = 0–15, chip 2 = 16–31, …).</summary>
    public int Index { get; set; }
    /// <summary>What's connected, e.g. "MASTER CAUTION (amber, behind insert)".</summary>
    public string? Label { get; set; }
    /// <summary>
    /// Brightness of this LED relative to the others, 1–100 %. Balances colours and mountings:
    /// a directly visible green LED might need 20 %, a red one behind an insert 100 %.
    /// </summary>
    public int TrimPercent { get; set; } = 100;
    /// <summary>The LED's colour, for the on-screen view.</summary>
    public LightColor? Color { get; set; }
}
