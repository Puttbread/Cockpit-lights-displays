using System.Text.Json;
using System.Text.RegularExpressions;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources.DcsBios;

/// <summary>Where a light's value lives in the DCS-BIOS export memory.</summary>
public sealed record DcsBiosLightBinding(LightDefinition Light, int Address, int Mask, int ShiftBy);

/// <summary>
/// Reads the control reference JSON files DCS-BIOS writes to
/// <c>Saved Games\DCS\Scripts\DCS-BIOS\doc\json</c> (one file per module, plus
/// <c>AircraftAliases.json</c> mapping each aircraft to its modules) and extracts the lights.
/// </summary>
public sealed partial class DcsBiosControlReference
{
    private const string AliasesFileName = "AircraftAliases.json";
    private static readonly HashSet<string> NonAircraftFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "AircraftAliases", "CommonData", "MetadataStart", "MetadataEnd", "NS430", "SuperCarrier",
    };

    private readonly Dictionary<string, List<string>> _aliases;

    public DcsBiosControlReference(string folder)
    {
        Folder = folder;
        _aliases = LoadAliases(folder);
        (AircraftNameAddress, AircraftNameLength) = LoadAircraftNameLocation(folder);
    }

    public string Folder { get; }

    /// <summary>Address of the "_ACFT_NAME" string in the export memory.</summary>
    public int AircraftNameAddress { get; }

    public int AircraftNameLength { get; }

    public bool FolderExists => Directory.Exists(Folder);

    /// <summary>Standard places DCS-BIOS writes its JSON files.</summary>
    public static IEnumerable<string> CandidateFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var dcs in new[] { "DCS", "DCS.openbeta", "DCS.release_server" })
        {
            yield return Path.Combine(profile, "Saved Games", dcs, "Scripts", "DCS-BIOS", "doc", "json");
        }
    }

    public static string? FindDefaultFolder() => CandidateFolders().FirstOrDefault(Directory.Exists);

    /// <summary>Aircraft names that have a control reference in the folder.</summary>
    public IReadOnlyList<string> ListAircraft()
    {
        if (_aliases.Count > 0) return _aliases.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        if (!FolderExists) return Array.Empty<string>();
        return Directory.EnumerateFiles(Folder, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(n => !NonAircraftFiles.Contains(n))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Loads the lights of an aircraft. Indicator lamps (<c>control_type: "led"</c>) are always
    /// included; with <paramref name="includeLightLevels"/>, dimmer knobs and light-intensity
    /// values (backlights, floodlights) are added as dimmable lights.
    /// Returns an empty list if no control reference is found.
    /// </summary>
    public IReadOnlyList<DcsBiosLightBinding> LoadAircraft(string aircraftName, bool includeLightLevels)
    {
        var modules = _aliases.TryGetValue(aircraftName, out var list) ? list : new List<string> { aircraftName };
        var result = new List<DcsBiosLightBinding>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var module in modules)
        {
            var path = Path.Combine(Folder, module + ".json");
            if (!File.Exists(path)) continue;
            foreach (var binding in ParseModule(File.ReadAllText(path), includeLightLevels))
            {
                if (seen.Add(binding.Light.Id)) result.Add(binding);
            }
        }

        return result;
    }

    /// <summary>Extracts the lights from one module's JSON text.</summary>
    public static IEnumerable<DcsBiosLightBinding> ParseModule(string json, bool includeLightLevels)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
        var results = new List<DcsBiosLightBinding>();

        foreach (var category in doc.RootElement.EnumerateObject())
        {
            if (category.Value.ValueKind != JsonValueKind.Object) continue;
            foreach (var controlProp in category.Value.EnumerateObject())
            {
                var control = controlProp.Value;
                if (control.ValueKind != JsonValueKind.Object) continue;

                var controlType = GetString(control, "control_type") ?? "";
                var identifier = GetString(control, "identifier") ?? controlProp.Name;
                var description = GetString(control, "description") ?? "";
                var categoryName = GetString(control, "category") ?? category.Name;

                if (!control.TryGetProperty("outputs", out var outputs) || outputs.ValueKind != JsonValueKind.Array) continue;
                var output = outputs.EnumerateArray().FirstOrDefault(o => GetString(o, "type") == "integer");
                if (output.ValueKind != JsonValueKind.Object) continue;

                var maxValue = GetInt(output, "max_value") ?? 1;
                // Some modules compute lamps in Lua and export them as plain on/off values
                // (e.g. the AH-64D's CMWS lamps): count those as lamps too, but not the
                // aircraft's external lights.
                var isLed = controlType == "led" ||
                    (controlType == "metadata" && maxValue == 1 && categoryName != "External Aircraft Model" &&
                     LampWordRegex().IsMatch(description));
                var isLightLevel = !isLed && includeLightLevels && maxValue >= 255 && LooksLikeLightLevel(identifier, description);
                if (!isLed && !isLightLevel) continue;

                var address = GetInt(output, "address");
                if (address is null) continue;
                var mask = GetInt(output, "mask") ?? 0xFFFF;
                var shift = GetInt(output, "shift_by") ?? 0;

                var light = new LightDefinition(
                    Id: identifier,
                    Name: MakeLabel(identifier, description),
                    Category: categoryName,
                    Color: LightColorGuesser.Guess(GetString(control, "color"), identifier, description),
                    MaxValue: Math.Max(1, maxValue),
                    SourceRef: $"0x{address:X4} mask 0x{mask:X4} >> {shift}")
                {
                    Description = description,
                    IsDimmable = maxValue > 1,
                };
                results.Add(new DcsBiosLightBinding(light, address.Value, mask, shift));
            }
        }

        return results;
    }

    private static bool LooksLikeLightLevel(string identifier, string description)
    {
        var text = identifier.Replace('_', ' ') + " " + description;
        return LightWordsRegex().IsMatch(text);
    }

    /// <summary>Uses the description as the label when it is short, minus any "(green)"-style colour note.</summary>
    private static string MakeLabel(string identifier, string description)
    {
        var cleaned = ColorNoteRegex().Replace(description, "").Trim();
        if (cleaned.Length is > 0 and <= 32) return cleaned;
        return identifier.Replace('_', ' ');
    }

    private static Dictionary<string, List<string>> LoadAliases(string folder)
    {
        var path = Path.Combine(folder, AliasesFileName);
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!File.Exists(path)) return result;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                result[prop.Name] = prop.Value.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!)
                    .ToList();
            }
        }
        catch (JsonException)
        {
            // A broken aliases file falls back to "one file per aircraft name".
        }
        return result;
    }

    private static (int Address, int Length) LoadAircraftNameLocation(string folder)
    {
        const int defaultAddress = 0x0000, defaultLength = 24;
        var path = Path.Combine(folder, "MetadataStart.json");
        if (!File.Exists(path)) return (defaultAddress, defaultLength);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var category in doc.RootElement.EnumerateObject())
            {
                if (category.Value.ValueKind == JsonValueKind.Object &&
                    category.Value.TryGetProperty("_ACFT_NAME", out var control) &&
                    control.TryGetProperty("outputs", out var outputs))
                {
                    foreach (var o in outputs.EnumerateArray())
                    {
                        if (GetString(o, "type") == "string" && GetInt(o, "address") is { } a)
                            return (a, GetInt(o, "max_length") ?? defaultLength);
                    }
                }
            }
        }
        catch (JsonException)
        {
        }
        return (defaultAddress, defaultLength);
    }

    private static string? GetString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    [GeneratedRegex(@"\b(LIGHTS?|LAMPS?|LTS?|BACKLIGHT|FLOOD|BRIGHT|BRIGHTNESS|BRT|ILLUM|ILLUMINATION|INTENSITY|DIMMER|DIM)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LightWordsRegex();

    [GeneratedRegex(@"\s*\(((light|dark|bright)\s+)?(green|red|amber|yellow|white|blue|orange)\)", RegexOptions.IgnoreCase)]
    private static partial Regex ColorNoteRegex();

    [GeneratedRegex(@"\b(light|lamp|indicator)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LampWordRegex();
}
