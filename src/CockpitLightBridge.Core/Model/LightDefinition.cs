namespace CockpitLightBridge.Core.Model;

/// <summary>A single cockpit light source the simulator reports.</summary>
/// <param name="Id">Unique id within the aircraft, e.g. "MASTER_CAUTION" or an X-Plane dataref.</param>
/// <param name="Name">Short label shown on the lamp tile.</param>
/// <param name="Category">Panel or group the light belongs to.</param>
/// <param name="Color">Colour when lit.</param>
/// <param name="MaxValue">Raw value that means "fully on". 1 for on/off lamps, larger for dimmable lights.</param>
/// <param name="SourceRef">Where the value comes from (DCS-BIOS address/mask, or X-Plane dataref), for display.</param>
public sealed record LightDefinition(
    string Id,
    string Name,
    string Category,
    LightColor Color,
    double MaxValue,
    string SourceRef)
{
    /// <summary>Longer description from the sim's documentation, if any.</summary>
    public string? Description { get; init; }

    /// <summary>True when the light has more than on/off states (backlights, dimmable lamps).</summary>
    public bool IsDimmable { get; init; }

    /// <summary>
    /// If set, the light is fully on when the raw value is at or above this, and off below it.
    /// Turns "ratio" style values (e.g. gear position 0..1) into on/off lamps.
    /// </summary>
    public double? OnThreshold { get; init; }
}
