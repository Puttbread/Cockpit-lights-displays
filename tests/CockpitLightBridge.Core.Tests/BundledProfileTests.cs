using CockpitLightBridge.Core.Sources.XPlane;

namespace CockpitLightBridge.Core.Tests;

/// <summary>Every X-Plane profile shipped with the app loads and makes sense.</summary>
public class BundledProfileTests
{
    public static IEnumerable<object[]> Profiles() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "profiles", "xplane"), "*.json").Select(p => new object[] { Path.GetFileName(p) });

    [Fact]
    public void ExpectedProfilesAreBundled()
    {
        var names = Profiles().Select(p => (string)p[0]).ToList();
        Assert.Contains("xplane12-generic.json", names);
        Assert.Contains("pc12.json", names);
        Assert.Contains("c208-caravan.json", names);
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void ProfileLoads(string file)
    {
        var profile = XPlaneProfile.Load(Path.Combine(AppContext.BaseDirectory, "profiles", "xplane", file));
        Assert.False(string.IsNullOrWhiteSpace(profile.Name));
        var lights = profile.ToLightDefinitions();
        Assert.NotEmpty(lights);
        // A dataref listed twice is dropped when loading, so each one must appear only once.
        Assert.Equal(profile.Lights.Count, lights.Count);
        foreach (var entry in profile.Lights)
        {
            Assert.Matches(@"^sim/[A-Za-z0-9_/]+(\[\d+\])?$", entry.Dataref);
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.Category));
        }
        Assert.All(lights, l => Assert.True(l.MaxValue > 0));
    }
}
