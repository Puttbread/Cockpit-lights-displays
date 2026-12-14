namespace CockpitLightBridge.Core.Model;

/// <summary>
/// The lights of one aircraft and their latest raw values. A source writes values from its
/// receive thread; the UI (and later the hardware output) reads them from another thread.
/// Reads and writes of a double are atomic on 64-bit Windows, and each value is independent,
/// so no lock is needed.
/// When the aircraft changes the source publishes a brand new <see cref="LightSet"/>.
/// </summary>
public sealed class LightSet
{
    private readonly double[] _values;

    public LightSet(string aircraftName, IReadOnlyList<LightDefinition> lights)
    {
        AircraftName = aircraftName;
        Lights = lights;
        _values = new double[lights.Count];
    }

    public static LightSet Empty(string aircraftName = "") => new(aircraftName, Array.Empty<LightDefinition>());

    public string AircraftName { get; }
    public IReadOnlyList<LightDefinition> Lights { get; }
    public int Count => Lights.Count;

    public double GetRawValue(int index) => Volatile.Read(ref _values[index]);

    public void SetRawValue(int index, double value) => Volatile.Write(ref _values[index], value);

    /// <summary>Brightness from 0 (off) to 1 (fully on).</summary>
    public double GetLevel(int index)
    {
        var light = Lights[index];
        var raw = GetRawValue(index);
        if (light.OnThreshold is { } threshold) return raw >= threshold ? 1 : 0;
        if (light.MaxValue <= 0) return 0;
        var level = raw / light.MaxValue;
        return level < 0 ? 0 : level > 1 ? 1 : level;
    }

    public void Clear() => Array.Clear(_values);
}
