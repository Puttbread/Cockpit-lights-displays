using System.Net;
using CockpitLightBridge.SimEmulator;

// Simulator emulator for testing Cockpit Light Bridge without DCS or X-Plane.
//
//   SimEmulator dcs     [--json <folder>] [--aircraft <name>] [--target <ip:port>]
//   SimEmulator xplane  [--port <port>]

var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
string? Option(string name, string? fallback = null)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

switch (mode)
{
    case "dcs":
    {
        var folder = Option("--json", Path.Combine(AppContext.BaseDirectory, "samples", "dcs-bios-json"))!;
        var aircraft = Option("--aircraft", "LightBridgeDemo")!;
        var target = IPEndPoint.Parse(Option("--target", "239.255.50.10:5010")!);
        new DcsBiosEmitter(folder, aircraft, target).Run(cts.Token, log: Console.WriteLine);
        break;
    }
    case "xplane":
    {
        var port = int.Parse(Option("--port", "49000")!);
        using var server = new FakeXPlaneServer(port);
        server.Run(cts.Token, Console.WriteLine);
        break;
    }
    default:
        Console.WriteLine("""
            Cockpit Light Bridge simulator emulator

              SimEmulator dcs     [--json <folder>] [--aircraft <name>] [--target <ip:port>]
                  Sends DCS-BIOS export data like DCS does. Defaults: the bundled
                  sample aircraft "LightBridgeDemo", target 239.255.50.10:5010.
                  To use a real aircraft's lights, point --json at your
                  Saved Games\DCS\Scripts\DCS-BIOS\doc\json folder, e.g. --aircraft FA-18C_hornet.

              SimEmulator xplane  [--port <port>]
                  Answers X-Plane RREF subscriptions like X-Plane does. Default port 49000.
                  (Don't run it while X-Plane itself is running on the same PC.)
            """);
        return 1;
}
return 0;
