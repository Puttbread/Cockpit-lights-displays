using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources.XPlane;

public sealed record XPlaneSettings
{
    /// <summary>The PC running X-Plane. 127.0.0.1 when it's the same PC.</summary>
    public string Host { get; init; } = "127.0.0.1";
    /// <summary>X-Plane's UDP receive port (Settings → Network, default 49000).</summary>
    public int Port { get; init; } = 49000;
    /// <summary>Path of the <see cref="XPlaneProfile"/> JSON file listing the lights.</summary>
    public string ProfilePath { get; init; } = "";
    /// <summary>How many times per second X-Plane sends each value.</summary>
    public int FrequencyHz { get; init; } = 20;
}

/// <summary>
/// Subscribes to the profile's datarefs with X-Plane's UDP RREF feature and keeps the
/// light values up to date. Re-subscribes automatically if X-Plane is started (or restarted)
/// after this source.
/// </summary>
public sealed class XPlaneSource : SimSourceBase
{
    private static readonly TimeSpan NoDataTimeout = TimeSpan.FromSeconds(3);
    private const int SioUdpConnReset = -1744830452; // Windows IOCTL: stop ICMP "port unreachable" breaking UDP receives.

    private readonly XPlaneSettings _settings;

    public XPlaneSource(XPlaneSettings settings) => _settings = settings;

    public override string DisplayName => "X-Plane 12";

    protected override void Run(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_settings.ProfilePath) || !File.Exists(_settings.ProfilePath))
        {
            SetStatus(SourceState.Error, $"X-Plane light profile not found: {_settings.ProfilePath}");
            return;
        }

        var profile = XPlaneProfile.Load(_settings.ProfilePath);
        var set = new LightSet(profile.Name, profile.ToLightDefinitions());
        PublishLights(set);

        var remote = new IPEndPoint(ResolveHost(_settings.Host), _settings.Port);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        socket.ReceiveTimeout = 500;
        if (OperatingSystem.IsWindows())
        {
            socket.IOControl(SioUdpConnReset, new byte[] { 0, 0, 0, 0 }, null);
        }

        var buffer = new byte[65536];
        var sinceData = Stopwatch.StartNew();
        var sinceSubscribe = Stopwatch.StartNew();
        var receiving = false;

        Subscribe(socket, remote, set, _settings.FrequencyHz);
        SetStatus(SourceState.Waiting, $"Waiting for X-Plane at {remote}. Is X-Plane running with a flight loaded?");

        try
        {
            while (!ct.IsCancellationRequested)
            {
                int received;
                try
                {
                    received = socket.Receive(buffer);
                }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.TimedOut or SocketError.ConnectionReset)
                {
                    received = 0;
                }

                if (received > 0 && XPlaneRref.TryDecodeReply(buffer.AsSpan(0, received), (index, value) =>
                    {
                        if ((uint)index < (uint)set.Count) set.SetRawValue(index, value);
                    }))
                {
                    CountPacket();
                    sinceData.Restart();
                    if (!receiving)
                    {
                        receiving = true;
                        SetStatus(SourceState.Receiving, $"Connected to X-Plane at {remote}, {set.Count} lights ({profile.Name})");
                    }
                }

                if (sinceData.Elapsed > NoDataTimeout)
                {
                    if (receiving)
                    {
                        receiving = false;
                        SetStatus(SourceState.Waiting, $"No data from X-Plane at {remote} for a few seconds (paused, loading, or closed?). Retrying…");
                    }
                    // X-Plane forgets subscriptions when it restarts, so ask again every few seconds.
                    if (sinceSubscribe.Elapsed > NoDataTimeout)
                    {
                        Subscribe(socket, remote, set, _settings.FrequencyHz);
                        sinceSubscribe.Restart();
                    }
                }
            }
        }
        finally
        {
            // Tell X-Plane to stop sending (frequency 0).
            try { Subscribe(socket, remote, set, 0); }
            catch (SocketException) { }
        }
    }

    private static void Subscribe(Socket socket, EndPoint remote, LightSet set, int frequencyHz)
    {
        for (var i = 0; i < set.Count; i++)
        {
            try
            {
                socket.SendTo(XPlaneRref.EncodeRequest(frequencyHz, i, set.Lights[i].Id), remote);
            }
            catch (SocketException)
            {
                // Network not ready; the next retry will try again.
            }
        }
    }

    private static IPAddress ResolveHost(string host)
    {
        if (IPAddress.TryParse(host, out var ip)) return ip;
        return Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
    }
}
