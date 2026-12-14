using System.Text.Json;
using System.Text.Json.Serialization;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources.XPlane;

/// <summary>
/// The list of X-Plane datarefs to show as lights. X-Plane has thousands of datarefs and
/// add-on aircraft add their own, so lights are listed in a JSON profile file:
/// <code>
/// {
///   "name": "X-Plane 12 generic annunciators",
///   "lights": [
///     { "name": "Master Caution", "category": "Master", "dataref": "sim/cockpit2/annunciators/master_caution", "color": "amber" },
///     { "name": "Panel Backlight", "category": "Lighting", "dataref": "sim/cockpit2/switches/instrument_brightness_ratio[0]", "color": "white", "dimmable": true },
///     { "name": "Nose Gear Down", "category": "Gear", "dataref": "sim/flightmodel2/gear/deploy_ratio[0]", "color": "green", "threshold": 0.99 }
///   ]
/// }
/// </code>
/// Array datarefs are written with the element in brackets, e.g. <c>engine_fires[0]</c>.
/// </summary>
public sealed class XPlaneProfile
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("lights")] public List<XPlaneLightEntry> Lights { get; set; } = new();

    public static XPlaneProfile Load(string path)
    {
        var profile = JsonSerializer.Deserialize<XPlaneProfile>(File.ReadAllText(path), JsonOptions)
                      ?? throw new InvalidDataException($"Empty profile: {path}");
        if (string.IsNullOrWhiteSpace(profile.Name)) profile.Name = Path.GetFileNameWithoutExtension(path);
        return profile;
    }

    /// <summary>Profiles in a folder, as (name, path), sorted by name. Unreadable files are skipped.</summary>
    public static IReadOnlyList<(string Name, string Path)> Discover(string folder)
    {
        if (!Directory.Exists(folder)) return Array.Empty<(string, string)>();
        var result = new List<(string, string)>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try { result.Add((Load(file).Name, file)); }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException) { }
        }
        return result.OrderBy(p => p.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public IReadOnlyList<LightDefinition> ToLightDefinitions()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<LightDefinition>();
        foreach (var entry in Lights)
        {
            if (string.IsNullOrWhiteSpace(entry.Dataref) || !seen.Add(entry.Dataref)) continue;
            var name = string.IsNullOrWhiteSpace(entry.Name) ? LastSegment(entry.Dataref) : entry.Name;
            var max = entry.Max is > 0 ? entry.Max.Value : 1;
            list.Add(new LightDefinition(
                Id: entry.Dataref,
                Name: name,
                Category: string.IsNullOrWhiteSpace(entry.Category) ? "General" : entry.Category,
                Color: LightColorGuesser.Guess(entry.Color, entry.Dataref, name),
                MaxValue: max,
                SourceRef: entry.Dataref)
            {
                Description = entry.Description,
                IsDimmable = entry.Dimmable,
                OnThreshold = entry.Threshold,
            });
        }
        return list;
    }

    private static string LastSegment(string dataref) => dataref[(dataref.LastIndexOf('/') + 1)..];
}

public sealed class XPlaneLightEntry
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("category")] public string? Category { get; set; }
    [JsonPropertyName("dataref")] public string Dataref { get; set; } = "";
    [JsonPropertyName("color")] public string? Color { get; set; }
    /// <summary>The dataref value that means "fully on". Default 1.</summary>
    [JsonPropertyName("max")] public double? Max { get; set; }
    /// <summary>True for brightness-style values (backlights, dimmers) rather than on/off lamps.</summary>
    [JsonPropertyName("dimmable")] public bool Dimmable { get; set; }
    /// <summary>Optional: fully on at or above this value, off below it (e.g. 0.99 for "gear down and locked").</summary>
    [JsonPropertyName("threshold")] public double? Threshold { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
}
