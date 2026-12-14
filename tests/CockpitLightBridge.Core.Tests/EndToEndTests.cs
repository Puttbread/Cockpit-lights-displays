using System.Net;
using CockpitLightBridge.Core.Sources;
using CockpitLightBridge.Core.Sources.DcsBios;
using CockpitLightBridge.Core.Sources.Demo;
using CockpitLightBridge.Core.Sources.XPlane;
using CockpitLightBridge.SimEmulator;

namespace CockpitLightBridge.Core.Tests;

/// <summary>Runs the emulators against the real sources over UDP on this machine.</summary>
public class EndToEndTests
{
    [Fact]
    public async Task DcsBios_source_follows_the_aircraft_and_light_states_sent_over_UDP()
    {
        var port = TestPaths.FreeUdpPort();
        using var source = new DcsBiosSource(new DcsBiosSettings { JsonFolder = TestPaths.SampleDcsJson, Port = port });
        source.Start();

        var emitter = new DcsBiosEmitter(TestPaths.SampleDcsJson, "LightBridgeDemo", new IPEndPoint(IPAddress.Loopback, port));
        emitter.FixedValues["MASTER_CAUTION"] = 1;
        emitter.FixedValues["MASTER_WARNING"] = 0;
        emitter.FixedValues["GEAR_LEFT_LT"] = 1;
        using var cts = new CancellationTokenSource();
        var emitting = Task.Run(() => emitter.Run(cts.Token, framesPerSecond: 50));

        try
        {
            Assert.True(TestPaths.WaitUntil(() => source.Lights.AircraftName == "LightBridgeDemo"), source.Status.Message);
            var set = source.Lights;
            int Index(string id) => set.Lights.ToList().FindIndex(l => l.Id == id);

            Assert.True(TestPaths.WaitUntil(() => set.GetLevel(Index("MASTER_CAUTION")) == 1));
            Assert.Equal(0, set.GetLevel(Index("MASTER_WARNING")));
            Assert.Equal(1, set.GetLevel(Index("GEAR_LEFT_LT")));
            Assert.Equal(SourceState.Receiving, source.Status.State);
            Assert.True(source.PacketsReceived > 0);
        }
        finally
        {
            cts.Cancel();
            await emitting;
        }
    }

    [Fact]
    public async Task XPlane_source_subscribes_receives_values_and_unsubscribes_on_stop()
    {
        using var server = new FakeXPlaneServer(0);
        server.ValueProvider = (dataref, _) => dataref switch
        {
            "sim/cockpit2/annunciators/master_caution" => 1,
            "sim/flightmodel2/gear/deploy_ratio[0]" => 0.5f,
            "sim/cockpit2/switches/instrument_brightness_ratio[0]" => 0.25f,
            _ => 0,
        };
        using var cts = new CancellationTokenSource();
        var serving = Task.Run(() => server.Run(cts.Token));

        var source = new XPlaneSource(new XPlaneSettings
        {
            Host = "127.0.0.1", Port = server.Port, ProfilePath = TestPaths.GenericXPlaneProfile,
        });

        try
        {
            source.Start();
            Assert.True(TestPaths.WaitUntil(() => source.Status.State == SourceState.Receiving), source.Status.Message);
            var set = source.Lights;
            int Index(string id) => set.Lights.ToList().FindIndex(l => l.Id == id);

            Assert.True(TestPaths.WaitUntil(() => set.GetLevel(Index("sim/cockpit2/annunciators/master_caution")) == 1));
            Assert.Equal(0, set.GetLevel(Index("sim/cockpit2/annunciators/master_warning")));
            Assert.Equal(0, set.GetLevel(Index("sim/flightmodel2/gear/deploy_ratio[0]")));  // half down: below threshold
            Assert.Equal(0.25, set.GetLevel(Index("sim/cockpit2/switches/instrument_brightness_ratio[0]")), 3);
            Assert.Equal(set.Count, server.SubscribedDatarefs.Count);

            source.Stop();
            Assert.True(TestPaths.WaitUntil(() => server.SubscribedDatarefs.Count == 0), "X-Plane subscriptions were not cancelled");
            Assert.Equal(SourceState.Stopped, source.Status.State);
        }
        finally
        {
            source.Dispose();
            cts.Cancel();
            await serving;
        }
    }

    [Fact]
    public async Task XPlane_source_waits_then_connects_when_X_Plane_starts_later()
    {
        var port = TestPaths.FreeUdpPort();
        using var source = new XPlaneSource(new XPlaneSettings { Host = "127.0.0.1", Port = port, ProfilePath = TestPaths.GenericXPlaneProfile });
        source.Start();
        Assert.True(TestPaths.WaitUntil(() => source.Status.State == SourceState.Waiting));

        using var server = new FakeXPlaneServer(port);
        using var cts = new CancellationTokenSource();
        var serving = Task.Run(() => server.Run(cts.Token));
        try
        {
            Assert.True(TestPaths.WaitUntil(() => source.Status.State == SourceState.Receiving, 10000), source.Status.Message);
        }
        finally
        {
            cts.Cancel();
            await serving;
        }
    }

    [Fact]
    public void XPlane_source_reports_a_missing_profile()
    {
        using var source = new XPlaneSource(new XPlaneSettings { ProfilePath = "nope.json" });
        source.Start();
        Assert.True(TestPaths.WaitUntil(() => source.Status.State == SourceState.Error));
        Assert.Contains("nope.json", source.Status.Message);
    }

    [Fact]
    public void Demo_source_animates_lights()
    {
        using var source = new DemoSource();
        source.Start();
        Assert.True(TestPaths.WaitUntil(() => source.Lights.Count > 0));
        var set = source.Lights;
        Assert.True(TestPaths.WaitUntil(() => Enumerable.Range(0, set.Count).Any(i => set.GetLevel(i) > 0)));
        source.Stop();
        Assert.Equal(SourceState.Stopped, source.Status.State);
    }
}
