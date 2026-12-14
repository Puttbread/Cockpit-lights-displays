using System.Buffers.Binary;
using System.Text;
using CockpitLightBridge.Core.Model;
using CockpitLightBridge.Core.Sources.XPlane;

namespace CockpitLightBridge.Core.Tests;

public class XPlaneTests
{
    [Fact]
    public void Rref_request_has_the_layout_X_Plane_expects()
    {
        var packet = XPlaneRref.EncodeRequest(20, 7, "sim/cockpit2/annunciators/master_caution");

        Assert.Equal(413, packet.Length);
        Assert.Equal("RREF\0", Encoding.ASCII.GetString(packet, 0, 5));
        Assert.Equal(20, BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(5)));
        Assert.Equal(7, BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(9)));
        Assert.Equal("sim/cockpit2/annunciators/master_caution", Encoding.ASCII.GetString(packet, 13, 40));
        Assert.All(packet.Skip(13 + 40), b => Assert.Equal(0, b));
    }

    [Fact]
    public void Rref_reply_decodes_every_value()
    {
        var reply = XPlaneRref.EncodeReply(new[] { (0, 1f), (5, 0.25f), (12, 0f) });
        var values = new List<(int, float)>();

        Assert.True(XPlaneRref.TryDecodeReply(reply, (i, v) => values.Add((i, v))));
        Assert.Equal(new[] { (0, 1f), (5, 0.25f), (12, 0f) }, values);
        Assert.False(XPlaneRref.TryDecodeReply(Encoding.ASCII.GetBytes("DATA*xxxxxxxx"), (_, _) => { }));
    }

    [Fact]
    public void Generic_profile_loads_with_thresholds_and_dimmable_lights()
    {
        var profile = XPlaneProfile.Load(TestPaths.GenericXPlaneProfile);
        var lights = profile.ToLightDefinitions();

        Assert.Equal("X-Plane 12 generic annunciators", profile.Name);
        Assert.Equal(lights.Count, lights.Select(l => l.Id).Distinct().Count());
        Assert.All(lights, l => Assert.True(l.Id.Length < 400));
        Assert.Equal(0.99, lights.Single(l => l.Id == "sim/flightmodel2/gear/deploy_ratio[0]").OnThreshold);
        Assert.True(lights.Single(l => l.Id == "sim/cockpit2/switches/instrument_brightness_ratio[0]").IsDimmable);
        Assert.Equal(LightColor.Red, lights.Single(l => l.Name == "MASTER WARNING").Color);
    }

    [Fact]
    public void Light_level_respects_threshold_and_max_value()
    {
        var set = new LightSet("t", new[]
        {
            new LightDefinition("gear", "Gear", "c", LightColor.Green, 1, "") { OnThreshold = 0.99 },
            new LightDefinition("bl", "Backlight", "c", LightColor.White, 1, "") { IsDimmable = true },
            new LightDefinition("dim", "Dimmer", "c", LightColor.White, 65535, "") { IsDimmable = true },
        });

        set.SetRawValue(0, 0.5); set.SetRawValue(1, 0.5); set.SetRawValue(2, 65535);
        Assert.Equal(0, set.GetLevel(0));
        Assert.Equal(0.5, set.GetLevel(1));
        Assert.Equal(1, set.GetLevel(2));

        set.SetRawValue(0, 1); set.SetRawValue(1, 3);
        Assert.Equal(1, set.GetLevel(0));
        Assert.Equal(1, set.GetLevel(1)); // clamped
    }
}
