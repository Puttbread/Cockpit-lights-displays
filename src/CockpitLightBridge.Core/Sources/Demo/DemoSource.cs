using System.Diagnostics;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources.Demo;

/// <summary>
/// A made-up aircraft whose lights animate on their own: blinking master caution, a gear
/// cycle, random annunciators, and a breathing backlight. Lets you try the app (and later,
/// test the LED board) without a simulator running.
/// </summary>
public sealed class DemoSource : SimSourceBase
{
    private const int TickMs = 50;

    public override string DisplayName => "Demo (no simulator needed)";

    public static IReadOnlyList<LightDefinition> CreateLights()
    {
        var lights = new List<LightDefinition>();
        void Add(string id, string name, string category, LightColor color, bool dimmable = false) =>
            lights.Add(new LightDefinition(id, name, category, color, 1, "demo") { IsDimmable = dimmable });

        Add("MASTER_WARNING", "MASTER WARNING", "Master", LightColor.Red);
        Add("MASTER_CAUTION", "MASTER CAUTION", "Master", LightColor.Amber);
        Add("FIRE_ENG_L", "L ENG FIRE", "Fire", LightColor.Red);
        Add("FIRE_ENG_R", "R ENG FIRE", "Fire", LightColor.Red);
        Add("FIRE_APU", "APU FIRE", "Fire", LightColor.Red);

        foreach (var (id, name) in new[]
                 {
                     ("L_GEN", "L GEN"), ("R_GEN", "R GEN"), ("L_FUEL_PRESS", "L FUEL PRESS"), ("R_FUEL_PRESS", "R FUEL PRESS"),
                     ("HYD_1", "HYD 1"), ("HYD_2", "HYD 2"), ("OIL_PRESS", "OIL PRESS"), ("BLEED_AIR", "BLEED AIR"),
                     ("ANTI_ICE", "ANTI ICE"), ("PITOT_HEAT", "PITOT HEAT"), ("LOW_FUEL", "LOW FUEL"), ("CABIN_ALT", "CABIN ALT"),
                 })
        {
            Add(id, name, "Caution Panel", LightColor.Amber);
        }

        Add("GEAR_NOSE", "NOSE", "Landing Gear", LightColor.Green);
        Add("GEAR_LEFT", "LEFT", "Landing Gear", LightColor.Green);
        Add("GEAR_RIGHT", "RIGHT", "Landing Gear", LightColor.Green);
        Add("GEAR_TRANSIT", "GEAR TRANSIT", "Landing Gear", LightColor.Red);

        Add("AP_ENGAGED", "AP", "Autopilot", LightColor.Green);
        Add("AP_HDG", "HDG", "Autopilot", LightColor.Green);
        Add("AP_ALT", "ALT", "Autopilot", LightColor.Green);
        Add("AP_NAV", "NAV", "Autopilot", LightColor.Green);
        Add("AP_DISC", "AP DISC", "Autopilot", LightColor.Red);

        Add("AOA_HIGH", "AOA HIGH", "AOA Indexer", LightColor.Green);
        Add("AOA_ON_SPEED", "ON SPEED", "AOA Indexer", LightColor.Amber);
        Add("AOA_LOW", "AOA LOW", "AOA Indexer", LightColor.Red);

        Add("BACKLIGHT_MAIN", "Main Panel Backlight", "Lighting", LightColor.White, dimmable: true);
        Add("BACKLIGHT_CONSOLE", "Console Backlight", "Lighting", LightColor.White, dimmable: true);
        Add("FLOOD", "Flood Light", "Lighting", LightColor.Blue, dimmable: true);
        return lights;
    }

    protected override void Run(CancellationToken ct)
    {
        var set = new LightSet("Demo Jet", CreateLights());
        PublishLights(set);
        SetStatus(SourceState.Receiving, $"Demo running, {set.Count} lights");

        int Index(string id)
        {
            for (var i = 0; i < set.Count; i++) if (set.Lights[i].Id == id) return i;
            throw new KeyNotFoundException(id);
        }

        var random = new Random(1234);
        var cautionIndexes = Enumerable.Range(0, set.Count).Where(i => set.Lights[i].Category == "Caution Panel").ToArray();
        var clock = Stopwatch.StartNew();
        double nextCautionChange = 0;

        while (!ct.IsCancellationRequested)
        {
            var t = clock.Elapsed.TotalSeconds;

            // A random caution comes and goes every couple of seconds; master caution blinks while any is lit.
            if (t >= nextCautionChange)
            {
                var i = cautionIndexes[random.Next(cautionIndexes.Length)];
                set.SetRawValue(i, set.GetRawValue(i) > 0 ? 0 : 1);
                nextCautionChange = t + 1 + random.NextDouble() * 2;
            }
            var anyCaution = cautionIndexes.Any(i => set.GetRawValue(i) > 0);
            set.SetRawValue(Index("MASTER_CAUTION"), anyCaution && (int)(t * 2) % 2 == 0 ? 1 : 0);

            // A fire warning every 30 s, for 4 s.
            var fire = t % 30 > 26;
            set.SetRawValue(Index("FIRE_ENG_L"), fire ? 1 : 0);
            set.SetRawValue(Index("MASTER_WARNING"), fire && (int)(t * 4) % 2 == 0 ? 1 : 0);

            // Gear cycle over 20 s: down and locked, in transit, up, in transit.
            var gear = t % 20;
            var down = gear < 8;
            var transit = gear is >= 8 and < 11 or >= 17;
            foreach (var id in new[] { "GEAR_NOSE", "GEAR_LEFT", "GEAR_RIGHT" }) set.SetRawValue(Index(id), down ? 1 : 0);
            set.SetRawValue(Index("GEAR_TRANSIT"), transit ? 1 : 0);

            // Autopilot modes step through a sequence.
            var ap = (int)(t / 3) % 5;
            set.SetRawValue(Index("AP_ENGAGED"), ap is >= 1 and <= 3 ? 1 : 0);
            set.SetRawValue(Index("AP_HDG"), ap == 1 || ap == 3 ? 1 : 0);
            set.SetRawValue(Index("AP_ALT"), ap >= 2 && ap <= 3 ? 1 : 0);
            set.SetRawValue(Index("AP_NAV"), ap == 3 ? 1 : 0);
            set.SetRawValue(Index("AP_DISC"), ap == 4 && (int)(t * 3) % 2 == 0 ? 1 : 0);

            // AOA indexer sweeps high → on speed → low.
            var aoa = Math.Sin(t * 0.7);
            set.SetRawValue(Index("AOA_HIGH"), aoa > 0.3 ? 1 : 0);
            set.SetRawValue(Index("AOA_ON_SPEED"), Math.Abs(aoa) <= 0.5 ? 1 : 0);
            set.SetRawValue(Index("AOA_LOW"), aoa < -0.3 ? 1 : 0);

            // Backlights breathe slowly.
            set.SetRawValue(Index("BACKLIGHT_MAIN"), 0.55 + 0.45 * Math.Sin(t * 0.5));
            set.SetRawValue(Index("BACKLIGHT_CONSOLE"), 0.4 + 0.4 * Math.Sin(t * 0.5 + 1));
            set.SetRawValue(Index("FLOOD"), t % 12 < 6 ? 0.3 : 0);

            CountPacket();
            if (ct.WaitHandle.WaitOne(TickMs)) break;
        }
    }
}
