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
