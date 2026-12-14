using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using CockpitLightBridge.Core.Sources.XPlane;

namespace CockpitLightBridge.SimEmulator;

/// <summary>
/// Pretends to be X-Plane: accepts RREF subscriptions on a UDP port and streams values back,
/// animating each dataref so lights switch on and off.
/// </summary>
public sealed class FakeXPlaneServer : IDisposable
{
    private readonly UdpClient _udp;
    private readonly ConcurrentDictionary<(IPEndPoint Client, int Index), (string Dataref, int Hz)> _subscriptions = new();

    public FakeXPlaneServer(int port)
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        Port = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    }

    public int Port { get; }

    /// <summary>Datarefs currently subscribed (for tests and logging).</summary>
    public IReadOnlyCollection<string> SubscribedDatarefs => _subscriptions.Values.Select(v => v.Dataref).Distinct().ToList();

    /// <summary>Returns the value to send for (dataref, seconds since start). Replace for tests.</summary>
    public Func<string, double, float> ValueProvider { get; set; } = DefaultValue;

    public void Run(CancellationToken ct, Action<string>? log = null)
    {
        var receiver = Task.Run(() => ReceiveLoop(ct, log), ct);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        log?.Invoke($"Fake X-Plane listening on UDP port {Port}. Ctrl+C to stop.");

        while (!ct.IsCancellationRequested)
        {
            var t = clock.Elapsed.TotalSeconds;
            foreach (var group in _subscriptions.ToArray().GroupBy(s => s.Key.Client))
            {
                // Like X-Plane, pack several values per packet.
                foreach (var chunk in group.Chunk(100))
                {
                    var reply = XPlaneRref.EncodeReply(chunk.Select(s => (s.Key.Index, ValueProvider(s.Value.Dataref, t))));
                    try { _udp.Send(reply, reply.Length, group.Key); }
                    catch (SocketException) { }
                }
            }
            if (ct.WaitHandle.WaitOne(50)) break;
        }

        try { receiver.Wait(TimeSpan.FromSeconds(1)); } catch (AggregateException) { }
    }

    private async Task ReceiveLoop(CancellationToken ct, Action<string>? log)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult result;
            try { result = await _udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (SocketException) { continue; }

            if (!XPlaneRref.TryDecodeRequest(result.Buffer, out var hz, out var index, out var dataref)) continue;
            var key = (result.RemoteEndPoint, index);
            if (hz == 0)
            {
                if (_subscriptions.TryRemove(key, out _)) log?.Invoke($"Unsubscribed {dataref}");
            }
            else if (_subscriptions.TryAdd(key, (dataref, hz)))
            {
                log?.Invoke($"Subscribed {dataref} at {hz} Hz (index {index}) from {result.RemoteEndPoint}");
            }
        }
    }

    /// <summary>Ratios sweep 0..1, autopilot status values step 0/1/2, everything else toggles on/off.</summary>
    public static float DefaultValue(string dataref, double seconds)
    {
        var phase = (Math.Abs(dataref.GetHashCode(StringComparison.Ordinal)) % 1000) / 1000.0;
        if (dataref.Contains("ratio", StringComparison.OrdinalIgnoreCase))
            return (float)(Math.Sin(seconds * 0.6 + phase * 6.28) * 0.5 + 0.5);
        if (dataref.EndsWith("_status", StringComparison.Ordinal))
            return (int)(seconds / 2 + phase * 3) % 3;
        var period = 2 + phase * 6;
        return (seconds + phase * period) % period < period / 2 ? 1 : 0;
    }

    public void Dispose() => _udp.Dispose();
}
