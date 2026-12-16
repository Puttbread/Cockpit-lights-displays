using System.Text;
using System.Text.Json;

namespace CockpitLightBridge.Core.Hardware;

public enum BlinkMode
{
    None,
    /// <summary>1 flash per second.</summary>
    Slow,
    /// <summary>3 flashes per second.</summary>
    Fast,
}

/// <summary>Which simulator light drives which LED, for one aircraft.</summary>
public sealed class MappingProfile
{
    public string Simulator { get; set; } = "";
    public string Aircraft { get; set; } = "";
    public List<LightMapping> Mappings { get; set; } = new();

    public IEnumerable<LightMapping> ForLight(string lightId) => Mappings.Where(m => m.LightId == lightId);
}

public sealed class LightMapping
{
    public string LightId { get; set; } = "";
    public string BoardId { get; set; } = "";
    /// <summary>Output on the board (0 to chips × 16 − 1).</summary>
    public int Output { get; set; }
    /// <summary>LED on when the light is off (e.g. a "gear not down" lamp made from a "gear down" value).</summary>
    public bool Invert { get; set; }
    public BlinkMode Blink { get; set; }
    /// <summary>Optional light whose brightness scales this LED: e.g. a panel-lighting dimmer for backlights.</summary>
    public string? DimWithLightId { get; set; }
    /// <summary>Brightness for this mapping, 1–100 % (on top of the output's own trim).</summary>
    public int IntensityPercent { get; set; } = 100;
}

/// <summary>Stores one mapping profile file per simulator + aircraft.</summary>
public sealed class MappingStore
{
    public MappingStore(string folder) => Folder = folder;

    public string Folder { get; }

    public string PathFor(string simulator, string aircraft) =>
        Path.Combine(Folder, $"{Safe(simulator)}__{Safe(aircraft)}.json");

    public MappingProfile Load(string simulator, string aircraft)
    {
        var path = PathFor(simulator, aircraft);
        if (File.Exists(path))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<MappingProfile>(File.ReadAllText(path), HardwareSetup.JsonOptions);
                if (profile is not null) return profile;
            }
            catch (JsonException)
            {
                // A broken file: start empty rather than crash. The file is left alone until the next save.
            }
        }
        return new MappingProfile { Simulator = simulator, Aircraft = aircraft };
    }

    public void Save(MappingProfile profile)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(PathFor(profile.Simulator, profile.Aircraft), JsonSerializer.Serialize(profile, HardwareSetup.JsonOptions));
    }

    private static string Safe(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in string.IsNullOrWhiteSpace(name) ? "none" : name)
            sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
        return sb.ToString();
    }
}
