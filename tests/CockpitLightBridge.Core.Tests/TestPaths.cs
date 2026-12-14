namespace CockpitLightBridge.Core.Tests;

internal static class TestPaths
{
    public static string SampleDcsJson => Path.Combine(AppContext.BaseDirectory, "samples", "dcs-bios-json");
    public static string GenericXPlaneProfile => Path.Combine(AppContext.BaseDirectory, "profiles", "xplane", "xplane12-generic.json");

    /// <summary>Polls until <paramref name="condition"/> is true or the timeout passes.</summary>
    public static bool WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(20);
        }
        return condition();
    }

    public static int FreeUdpPort()
    {
        using var s = new System.Net.Sockets.UdpClient(0);
        return ((System.Net.IPEndPoint)s.Client.LocalEndPoint!).Port;
    }
}
