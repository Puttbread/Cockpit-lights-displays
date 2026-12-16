using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Hardware;

/// <summary>Where an LED is: a board and an output on it.</summary>
public readonly record struct OutputAddress(string BoardId, int Output);

public enum TestPattern
{
    None,
    /// <summary>Every output on (at its trim).</summary>
    AllOn,
    /// <summary>One output at a time, in order, across every board.</summary>
    Walk,
    /// <summary>Only <see cref="OutputEngine.TestOutput"/>.</summary>
    Single,
}

/// <summary>
/// Turns simulator light levels into the brightness byte for every LED of every controller:
/// mapping (invert, blink, dim-with, intensity) × output trim × master brightness, then the
/// gamma curve. Several lights mapped to one LED: the brightest wins.
/// </summary>
public sealed class OutputEngine
{
    private LightSet? _indexedSet;
    private Dictionary<string, int> _lightIndex = new();

    public TestPattern Test { get; set; }
    public OutputAddress? TestOutput { get; set; }
    /// <summary>How long each output stays on in the walk test.</summary>
    public double WalkStepSeconds { get; set; } = 0.5;
    /// <summary>The output lit by the walk test right now (for the UI).</summary>
    public OutputAddress? WalkCurrent { get; private set; }

    /// <summary>Brightness per output for each enabled controller, keyed by controller id.</summary>
    public Dictionary<string, byte[]> Compute(LightSet? lights, MappingProfile? profile, HardwareSetup setup, double timeSeconds)
    {
        var result = new Dictionary<string, byte[]>();
        var levels = new Dictionary<string, double[]>();
        foreach (var c in setup.Controllers)
        {
            levels[c.Id] = new double[c.TotalOutputs];
        }

        if (Test == TestPattern.None)
        {
            if (lights is not null && profile is not null) ApplyMappings(lights, profile, setup, timeSeconds, levels);
        }
        else
        {
            ApplyTest(setup, timeSeconds, levels);
        }

        var master = Math.Clamp(setup.MasterBrightnessPercent, 0, 100) / 100.0;
        foreach (var c in setup.Controllers)
        {
            var lv = levels[c.Id];
            var bytes = new byte[lv.Length];
            foreach (var board in c.Boards)
            {
                var first = c.FirstOutputOf(board);
                for (var o = 0; o < board.OutputCount && first + o < lv.Length; o++)
                {
                    var level = lv[first + o];
                    if (level <= 0) continue;
                    var trim = Math.Clamp(board.FindOutput(o)?.TrimPercent ?? 100, 1, 100) / 100.0;
                    bytes[first + o] = ToByte(level * trim * master, setup.Gamma);
                }
            }
            result[c.Id] = bytes;
        }
        return result;
    }

    /// <summary>Perceived brightness 0..1 to a PWM byte. Anything above zero stays at least 1.</summary>
    public static byte ToByte(double level, double gamma)
    {
        if (level <= 0) return 0;
        var v = Math.Round(Math.Pow(Math.Min(level, 1), gamma <= 0 ? 1 : gamma) * 255);
        return (byte)Math.Clamp(v, 1, 255);
    }

    private void ApplyMappings(LightSet lights, MappingProfile profile, HardwareSetup setup, double t, Dictionary<string, double[]> levels)
    {
        if (!ReferenceEquals(lights, _indexedSet))
        {
            _indexedSet = lights;
            _lightIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < lights.Count; i++) _lightIndex.TryAdd(lights.Lights[i].Id, i);
        }

        foreach (var m in profile.Mappings)
        {
            if (!_lightIndex.TryGetValue(m.LightId, out var index)) continue;
            if (setup.FindBoard(m.BoardId) is not { } found) continue;
            var (controller, board) = found;
            if (m.Output < 0 || m.Output >= board.OutputCount) continue;

            var level = lights.GetLevel(index);
            if (m.Invert) level = 1 - level;
            if (level > 0 && m.Blink != BlinkMode.None)
            {
                var hz = m.Blink == BlinkMode.Fast ? 3.0 : 1.0;
                if ((t * hz) % 1.0 >= 0.5) level = 0;
            }
            if (level > 0 && !string.IsNullOrEmpty(m.DimWithLightId) && _lightIndex.TryGetValue(m.DimWithLightId, out var dimIndex))
            {
                level *= lights.GetLevel(dimIndex);
            }
            level *= Math.Clamp(m.IntensityPercent, 1, 100) / 100.0;

            var slot = controller.FirstOutputOf(board) + m.Output;
            var arr = levels[controller.Id];
            if (slot < arr.Length && level > arr[slot]) arr[slot] = level;
        }
    }

    private void ApplyTest(HardwareSetup setup, double t, Dictionary<string, double[]> levels)
    {
        WalkCurrent = null;
        switch (Test)
        {
            case TestPattern.AllOn:
                foreach (var c in setup.Controllers) Array.Fill(levels[c.Id], 1.0);
                break;

            case TestPattern.Single when TestOutput is { } single:
                SetLevel(setup, single, levels);
                break;

            case TestPattern.Walk:
            {
                var all = setup.Controllers.SelectMany(c => c.Boards)
                    .SelectMany(b => Enumerable.Range(0, b.OutputCount).Select(o => new OutputAddress(b.Id, o)))
                    .ToList();
                if (all.Count == 0) break;
                var step = (int)(t / Math.Max(0.05, WalkStepSeconds)) % all.Count;
                WalkCurrent = all[step];
                SetLevel(setup, all[step], levels);
                break;
            }
        }
    }

    private static void SetLevel(HardwareSetup setup, OutputAddress address, Dictionary<string, double[]> levels)
    {
        if (setup.FindBoard(address.BoardId) is not { } found) return;
        var slot = found.Controller.FirstOutputOf(found.Board) + address.Output;
        var arr = levels[found.Controller.Id];
        if (address.Output >= 0 && address.Output < found.Board.OutputCount && slot < arr.Length) arr[slot] = 1.0;
    }
}
