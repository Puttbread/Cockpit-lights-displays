using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Hardware;

/// <summary>
/// Runs the LED outputs: computes every LED's brightness from the simulator lights and the
/// aircraft's mapping, and keeps a connection to each enabled controller.
/// </summary>
public sealed class OutputManager : IDisposable
{
    private readonly Dictionary<string, ControllerConnection> _connections = new();
    private readonly Dictionary<string, string> _connectionPorts = new();
    private readonly Dictionary<string, VirtualBoard> _virtualBoards = new();
    private Dictionary<string, byte[]> _lastValues = new();

    public OutputManager(HardwareSetup setup) => Setup = setup;

    public HardwareSetup Setup { get; private set; }
    public OutputEngine Engine { get; } = new();
    public bool IsRunning { get; private set; }

    /// <summary>The brightness last computed for each controller's outputs, keyed by controller id.</summary>
    public IReadOnlyDictionary<string, byte[]> LastValues => _lastValues;

    public ControllerConnection? GetConnection(string controllerId) => _connections.GetValueOrDefault(controllerId);

    /// <summary>The simulated board behind a controller whose port is <see cref="HardwareSetup.VirtualPort"/>.</summary>
    public VirtualBoard? GetVirtualBoard(string controllerId)
    {
        lock (_virtualBoards) return _virtualBoards.GetValueOrDefault(controllerId);
    }

    public byte GetValue(string boardId, int output)
    {
        if (Setup.FindBoard(boardId) is not { } found) return 0;
        var values = _lastValues.GetValueOrDefault(found.Controller.Id);
        var slot = found.Controller.FirstOutputOf(found.Board) + output;
        return values is not null && slot < values.Length ? values[slot] : (byte)0;
    }

    public void Start()
    {
        IsRunning = true;
        SyncConnections();
    }

    public void Stop()
    {
        IsRunning = false;
        foreach (var c in _connections.Values) c.Dispose();
        _connections.Clear();
        _connectionPorts.Clear();
    }

    /// <summary>Uses a changed hardware setup: reconnects controllers whose port changed and resends configs.</summary>
    public void ApplySetup(HardwareSetup setup)
    {
        Setup = setup;
        if (IsRunning) SyncConnections();
    }

    /// <summary>Computes the outputs and passes them to the connections. Call regularly (e.g. 30 times a second).</summary>
    public void Update(LightSet? lights, MappingProfile? profile, double timeSeconds)
    {
        _lastValues = Engine.Compute(lights, profile, Setup, timeSeconds);
        foreach (var (id, connection) in _connections)
        {
            if (_lastValues.TryGetValue(id, out var values)) connection.SetOutputs(values);
        }
    }

    private void SyncConnections()
    {
        var wanted = Setup.Controllers.Where(c => c.Enabled && c.Validate() is null).ToDictionary(c => c.Id);

        foreach (var id in _connections.Keys.ToList())
        {
            if (!wanted.TryGetValue(id, out var c) || _connectionPorts[id] != c.PortName)
            {
                _connections[id].Dispose();
                _connections.Remove(id);
                _connectionPorts.Remove(id);
            }
        }

        foreach (var c in wanted.Values)
        {
            if (_connections.TryGetValue(c.Id, out var existing))
            {
                existing.SetConfig(c.ToBoardConfig());
                continue;
            }
            var port = c.PortName;
            Func<IBoardTransport> factory = port == HardwareSetup.VirtualPort
                ? () => new VirtualBoardTransport(GetOrCreateVirtualBoard(c.Id))
                : () => new SerialBoardTransport(port);
            var connection = new ControllerConnection(c.Name, factory, c.ToBoardConfig());
            _connections[c.Id] = connection;
            _connectionPorts[c.Id] = port;
            connection.Start();
        }
    }

    private VirtualBoard GetOrCreateVirtualBoard(string id)
    {
        lock (_virtualBoards)
        {
            if (!_virtualBoards.TryGetValue(id, out var board)) _virtualBoards[id] = board = new VirtualBoard();
            return board;
        }
    }

    public void Dispose() => Stop();
}
