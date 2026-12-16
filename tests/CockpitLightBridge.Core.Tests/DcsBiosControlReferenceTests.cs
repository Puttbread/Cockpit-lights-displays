using CockpitLightBridge.Core.Model;
using CockpitLightBridge.Core.Sources.DcsBios;

namespace CockpitLightBridge.Core.Tests;

public class DcsBiosControlReferenceTests
{
    [Fact]
    public void Lists_aircraft_from_the_aliases_file()
    {
        var reference = new DcsBiosControlReference(TestPaths.SampleDcsJson);
        Assert.Equal(new[] { "LightBridgeDemo" }, reference.ListAircraft());
        Assert.Equal(0, reference.AircraftNameAddress);
        Assert.Equal(24, reference.AircraftNameLength);
    }

    [Fact]
    public void Loads_only_indicator_lamps_by_default()
    {
        var lights = new DcsBiosControlReference(TestPaths.SampleDcsJson).LoadAircraft("LightBridgeDemo", includeLightLevels: false);

        Assert.Equal(26, lights.Count);
        Assert.All(lights, l => Assert.False(l.Light.IsDimmable));
        Assert.DoesNotContain(lights, l => l.Light.Id is "MODE_SW" or "RADIO_FREQ" or "RPM_L" or "CONSOLES_DIMMER");
    }

    [Fact]
    public void Adds_dimmers_but_not_other_gauges_when_light_levels_are_included()
    {
        var lights = new DcsBiosControlReference(TestPaths.SampleDcsJson).LoadAircraft("LightBridgeDemo", includeLightLevels: true);

        Assert.Equal(29, lights.Count);
        var dimmer = Assert.Single(lights, l => l.Light.Id == "CONSOLES_DIMMER");
        Assert.True(dimmer.Light.IsDimmable);
        Assert.Equal(65535, dimmer.Light.MaxValue);
        Assert.DoesNotContain(lights, l => l.Light.Id == "RPM_L");
    }

    [Fact]
    public void Reads_address_mask_shift_colour_and_label()
    {
        var lights = new DcsBiosControlReference(TestPaths.SampleDcsJson).LoadAircraft("LightBridgeDemo", false)
            .ToDictionary(l => l.Light.Id);

        var warning = lights["MASTER_WARNING"];
        Assert.Equal((0x5000, 0x0002, 1), (warning.Address, warning.Mask, warning.ShiftBy));
        Assert.Equal(LightColor.Red, warning.Light.Color);            // explicit "color" field
        Assert.Equal(LightColor.Yellow, lights["MASTER_CAUTION"].Light.Color);

        var aoaLow = lights["AOA_LOW"].Light;
        Assert.Equal(LightColor.Red, aoaLow.Color);                   // "(red)" in the description
        Assert.Equal("AOA Indexer Low", aoaLow.Name);                 // colour note stripped from label
        Assert.Equal("AOA Indexer", aoaLow.Category);
    }

    [Fact]
    public void Missing_folder_gives_no_aircraft_rather_than_an_error()
    {
        var reference = new DcsBiosControlReference(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid()));
        Assert.Empty(reference.ListAircraft());
        Assert.Empty(reference.LoadAircraft("FA-18C_hornet", true));
    }
}

/// <summary>
/// The F/A-18C needs no profile: DCS-BIOS describes its lights. This JSON has the same shape
/// as DCS-BIOS's generated FA-18C_hornet.json, with real identifiers and categories from the
/// DCS-BIOS Hornet module (addresses are made up).
/// </summary>
public class HornetControlReferenceTests
{
    private const string HornetJson = """
    {
      "Master Caution Light": {
        "MASTER_CAUTION_LT": { "category": "Master Caution Light", "control_type": "led", "description": "MASTER CAUTION Light (yellow)", "identifier": "MASTER_CAUTION_LT",
          "inputs": [], "outputs": [ { "address": 29708, "description": "0 if light is off, 1 if light is on", "mask": 512, "max_value": 1, "shift_by": 9, "suffix": "", "type": "integer" } ] }
      },
      "Flaps, Landing Gear, Stores Indicator Panel": {
        "FLP_LG_NOSE_GEAR_LT": { "category": "Flaps, Landing Gear, Stores Indicator Panel", "control_type": "led", "description": "NOSE Gear Light (green)", "identifier": "FLP_LG_NOSE_GEAR_LT",
          "inputs": [], "outputs": [ { "address": 29812, "mask": 2048, "max_value": 1, "shift_by": 11, "suffix": "", "type": "integer" } ] }
      },
      "Internal Lights": {
        "CONSOLE_INT_LT": { "category": "Internal Lights", "control_type": "analog_gauge", "description": "Console Lightning (light green)", "identifier": "CONSOLE_INT_LT",
          "inputs": [], "outputs": [ { "address": 30138, "mask": 65535, "max_value": 65535, "shift_by": 0, "suffix": "", "type": "integer" } ] }
      },
      "Interior Lights Panel": {
        "WARN_CAUTION_DIMMER": { "category": "Interior Lights Panel", "control_type": "limited_dial", "description": "WARN/CAUTION Light Dimmer", "identifier": "WARN_CAUTION_DIMMER",
          "inputs": [], "outputs": [ { "address": 30022, "mask": 65535, "max_value": 65535, "shift_by": 0, "suffix": "", "type": "integer" } ] }
      },
      "Integrated Fuel/Engine Indicator (IFEI)": {
        "IFEI_FUEL_UP": { "category": "Integrated Fuel/Engine Indicator (IFEI)", "control_type": "display", "description": "Fuel Up", "identifier": "IFEI_FUEL_UP",
          "inputs": [], "outputs": [ { "address": 29992, "max_length": 6, "suffix": "", "type": "string" } ] }
      }
    }
    """;

    [Fact]
    public void LampsAlwaysIncluded()
    {
        var lights = DcsBiosControlReference.ParseModule(HornetJson, includeLightLevels: false).Select(b => b.Light).ToList();
        Assert.Equal(new[] { "MASTER_CAUTION_LT", "FLP_LG_NOSE_GEAR_LT" }, lights.Select(l => l.Id));
        Assert.Equal(LightColor.Yellow, lights[0].Color);
        Assert.Equal("MASTER CAUTION Light", lights[0].Name);
        Assert.Equal(LightColor.Green, lights[1].Color);
    }

    [Fact]
    public void LightingLevelsWhenAskedForButNotDisplays()
    {
        var lights = DcsBiosControlReference.ParseModule(HornetJson, includeLightLevels: true).Select(b => b.Light).ToList();
        Assert.Equal(new[] { "MASTER_CAUTION_LT", "FLP_LG_NOSE_GEAR_LT", "CONSOLE_INT_LT", "WARN_CAUTION_DIMMER" }, lights.Select(l => l.Id));
        var console = lights[2];
        Assert.True(console.IsDimmable);
        Assert.Equal("Console Lightning", console.Name);
        Assert.Equal(LightColor.Green, console.Color);
    }
}

public class ComputedLampTests
{
    // Shapes from DCS-BIOS: the AH-64D's CMWS lamps are computed in Lua (control_type "metadata"),
    // the Hornet's external lights come from draw arguments, and radio frequencies are plain integers.
    private const string Json = """
    {
      "PLT CMWS": {
        "PLT_CMWS_R_BRT_L": { "category": "PLT CMWS", "control_type": "metadata", "description": "R light, bright (orange)", "identifier": "PLT_CMWS_R_BRT_L",
          "inputs": [], "outputs": [ { "address": 33000, "mask": 1, "max_value": 1, "shift_by": 0, "suffix": "", "type": "integer" } ] }
      },
      "External Aircraft Model": {
        "EXT_STROBE_LIGHTS": { "category": "External Aircraft Model", "control_type": "metadata", "description": "Strobe Lights (red)", "identifier": "EXT_STROBE_LIGHTS",
          "inputs": [], "outputs": [ { "address": 33002, "mask": 2, "max_value": 1, "shift_by": 1, "suffix": "", "type": "integer" } ] }
      },
      "Radio": {
        "COMM1_FREQ": { "category": "Radio", "control_type": "metadata", "description": "COMM1 frequency", "identifier": "COMM1_FREQ",
          "inputs": [], "outputs": [ { "address": 33004, "mask": 65535, "max_value": 65535, "shift_by": 0, "suffix": "", "type": "integer" } ] }
      }
    }
    """;

    [Fact]
    public void ComputedCockpitLampsAreIncluded()
    {
        var lights = DcsBiosControlReference.ParseModule(Json, includeLightLevels: true).Select(b => b.Light).ToList();
        var lamp = Assert.Single(lights);
        Assert.Equal("PLT_CMWS_R_BRT_L", lamp.Id);
        Assert.Equal("R light, bright", lamp.Name);
        Assert.False(lamp.IsDimmable);
    }
}
