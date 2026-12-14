using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources.DcsBios;

public sealed record DcsBiosSettings
{
    /// <summary>Folder with DCS-BIOS's control reference JSON files. Empty = auto-detect.</summary>
    public string JsonFolder { get; init; } = "";
    public string MulticastGroup { get; init; } = "239.255.50.10";
    public int Port { get; init; } = 5010;
    /// <summary>Also show dimmer knobs and light-intensity values, not only indicator lamps.</summary>
    public bool IncludeLightLevels { get; init; }
}

/// <summary>
/// Receives the DCS-BIOS export stream (UDP multicast 239.255.50.10:5010 by default),
/// follows the loaded aircraft, and keeps each light's value up to date.
/// </summary>
public sealed class DcsBiosSource : SimSourceBase
{
    private static readonly TimeSpan NoDataTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MissingReferenceRetry = TimeSpan.FromSeconds(5);

    private readonly DcsBiosSettings _settings;
    private readonly DcsBiosMemory _memory = new();
    private Socket? _socket;

    private DcsBiosControlReference _reference = null!;
    private string _aircraft = "";
    private IReadOnlyList<DcsBiosLightBinding> _bindings = Array.Empty<DcsBiosLightBinding>();
    private LightSet _set = LightSet.Empty();
    private readonly Stopwatch _sinceReferenceLoad = new();

    public DcsBiosSource(DcsBiosSettings settings) => _settings = settings;

    public override string DisplayName => "DCS World (DCS-BIOS)";

    /// <summary>The JSON folder actually in use (after auto-detection).</summary>
    public string ResolvedJsonFolder { get; private set; } = "";

    protected override void Run(CancellationToken ct)
    {
        ResolvedJsonFolder = string.IsNullOrWhiteSpace(_settings.JsonFolder)
            ? DcsBiosControlReference.FindDefaultFolder() ?? DcsBiosControlReference.CandidateFolders().First()
            : _settings.JsonFolder;
        _reference = new DcsBiosControlReference(ResolvedJsonFolder);
        _memory.Clear();
        _aircraft = "";
        _bindings = Array.Empty<DcsBiosLightBinding>();
        _set = LightSet.Empty();
        PublishLights(_set);

        var parser = new DcsBiosProtocolParser();
        parser.Write += _memory.Write;
        parser.UpdateComplete += OnUpdateComplete;

        using var socket = OpenSocket(out var multicastJoined);
        _socket = socket;

        var waitingMessage = $"Waiting for DCS-BIOS data on {_settings.MulticastGroup}:{_settings.Port}. Is DCS running with DCS-BIOS installed?";
        if (!multicastJoined) waitingMessage += " (Could not join the multicast group; only direct UDP will be received.)";
        if (!_reference.FolderExists) waitingMessage += $" Warning: DCS-BIOS JSON folder not found: {ResolvedJsonFolder}";
        SetStatus(SourceState.Waiting, waitingMessage);

        var buffer = new byte[65536];
        var lastData = Stopwatch.StartNew();
        var everReceived = false;

        while (!ct.IsCancellationRequested)
        {
            int received;
            try
            {
                received = socket.Receive(buffer);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                received = 0;
            }

            if (received > 0)
            {
                parser.Process(buffer.AsSpan(0, received));
                CountPacket();
                lastData.Restart();
                everReceived = true;
            }
            else if (everReceived && lastData.Elapsed > NoDataTimeout)
            {
                SetStatus(SourceState.Waiting, "No data from DCS-BIOS for a few seconds (paused, in menus, or DCS closed).");
            }
        }
    }

    protected override void OnStopRequested()
    {
        try { _socket?.Close(); } catch (ObjectDisposedException) { }
    }

    private Socket OpenSocket(out bool multicastJoined)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        // Let other DCS-BIOS tools (Hub, Arduino bridges) listen on the same port at the same time.
        socket.ExclusiveAddressUse = false;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        socket.Bind(new IPEndPoint(IPAddress.Any, _settings.Port));
        socket.ReceiveTimeout = 1000;
        socket.ReceiveBufferSize = 1 << 20;

        multicastJoined = false;
        if (IPAddress.TryParse(_settings.MulticastGroup, out var group))
        {
            // Join on the default interface and on loopback: on PCs with VPNs or several network
            // adapters, DCS's multicast traffic sometimes only arrives on one of them.
            foreach (var nic in new[] { IPAddress.Any, IPAddress.Loopback })
            {
                try
                {
                    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(group, nic));
                    multicastJoined = true;
                }
                catch (SocketException)
                {
                }
            }
        }
        return socket;
    }

    private void OnUpdateComplete()
    {
        var name = _memory.ReadString(_reference.AircraftNameAddress, _reference.AircraftNameLength);
        var noAircraft = name.Length == 0 || name == "NONE";

        if (name != _aircraft)
        {
            _aircraft = name;
            LoadAircraft(noAircraft);
        }
        else if (!noAircraft && _bindings.Count == 0 && _sinceReferenceLoad.Elapsed > MissingReferenceRetry)
        {
            // DCS-BIOS writes its JSON files when a mission starts, which can be just after the
            // first frames arrive, so keep trying for a while.
            _reference = new DcsBiosControlReference(ResolvedJsonFolder);
            LoadAircraft(false);
        }

        var set = _set;
        for (var i = 0; i < _bindings.Count; i++)
        {
            var b = _bindings[i];
            set.SetRawValue(i, _memory.ReadInteger(b.Address, b.Mask, b.ShiftBy));
        }

        if (noAircraft)
            SetStatus(SourceState.Receiving, "Connected to DCS-BIOS. No aircraft loaded (in the menus?).");
        else if (_bindings.Count == 0)
            SetStatus(SourceState.Receiving, $"Connected: {name}, but no DCS-BIOS control reference found for it in {ResolvedJsonFolder}");
        else
            SetStatus(SourceState.Receiving, $"Connected: {name}, {_bindings.Count} lights");
    }

    private void LoadAircraft(bool noAircraft)
    {
        _bindings = noAircraft ? Array.Empty<DcsBiosLightBinding>() : _reference.LoadAircraft(_aircraft, _settings.IncludeLightLevels);
        _sinceReferenceLoad.Restart();
        _set = new LightSet(noAircraft ? "" : _aircraft, _bindings.Select(b => b.Light).ToList());
        PublishLights(_set);
    }
}
