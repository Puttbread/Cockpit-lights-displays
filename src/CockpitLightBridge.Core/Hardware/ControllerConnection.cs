using System.Diagnostics;
using CockpitLightBridge.Core.Hardware.Protocol;

namespace CockpitLightBridge.Core.Hardware;

public enum ConnectionState
{
    Stopped,
    Connecting,
    Connected,
    Error,
}

/// <summary>
/// Keeps one controller board up to date over its transport, on a background thread:
/// connects (and reconnects after unplugging), sends the configuration, then streams output
/// brightness. Sends only what changed, a full refresh every second, and keepalives so the
/// board's failsafe doesn't trip.
/// </summary>
public sealed class ControllerConnection : IDisposable
{
    private static readonly TimeSpan HelloInterval = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan BootTimeout = TimeSpan.FromSeconds(10);   // old Nano bootloaders take several seconds
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SendInterval = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan FullRefreshInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan Never = TimeSpan.FromDays(-1);
    private const int MergeGap = 6;  // join changed ranges closer than this (a packet costs ~6 bytes)

    private readonly Func<IBoardTransport> _transportFactory;
    private readonly object _gate = new();
    private Thread? _thread;
    private CancellationTokenSource? _cts;
    private BoardConfig _desiredConfig;
    private bool _configChanged = true;
    private byte[] _desired = Array.Empty<byte>();
    private readonly Queue<byte[]> _requests = new();

    public ControllerConnection(string name, Func<IBoardTransport> transportFactory, BoardConfig config)
    {
        Name = name;
        _transportFactory = transportFactory;
        _desiredConfig = config;
    }

    public string Name { get; }
    public ConnectionState State { get; private set; } = ConnectionState.Stopped;
    public string StatusMessage { get; private set; } = "Not connected";
    public BoardInfo? Info { get; private set; }
    public IReadOnlyList<byte>? ChainStatus { get; private set; }
    public string? LastBoardMessage { get; private set; }
    public long PacketsSent { get; private set; }
    public int BoardErrors { get; private set; }

    public void Start()
    {
        lock (_gate)
        {
            if (_thread is not null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _thread = new Thread(() => Run(token)) { IsBackground = true, Name = $"Board {Name}" };
            _thread.Start();
        }
    }

    public void Stop()
    {
        Thread? thread;
        lock (_gate)
        {
            thread = _thread;
            _thread = null;
            _cts?.Cancel();
        }
        thread?.Join(TimeSpan.FromSeconds(2));
        SetStatus(ConnectionState.Stopped, "Not connected");
    }

    public void Dispose() => Stop();

    /// <summary>The brightness every output should have now (copied).</summary>
    public void SetOutputs(byte[] values)
    {
        lock (_gate) _desired = (byte[])values.Clone();
    }

    public void SetConfig(BoardConfig config)
    {
        lock (_gate)
        {
            if (SameConfig(config, _desiredConfig)) return;
            _desiredConfig = config;
            _configChanged = true;
        }
    }

    public void RequestChainCheck() => Enqueue(BoardProtocol.ChainCheck());

    public void RequestLampTest(int durationMs) => Enqueue(BoardProtocol.LampTest(durationMs, 255));

    private void Enqueue(byte[] frame)
    {
        lock (_gate) _requests.Enqueue(frame);
    }

    private void SetStatus(ConnectionState state, string message)
    {
        State = state;
        StatusMessage = message;
    }

    private void Run(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            IBoardTransport? transport = null;
            try
            {
                SetStatus(ConnectionState.Connecting, "Connecting…");
                transport = _transportFactory();
                transport.Open();
                SetStatus(ConnectionState.Connecting, $"Waiting for the board on {transport.Name} to start…");
                RunConnected(transport, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never let a board problem take the app down: report it and retry.
                if (ct.IsCancellationRequested) break;
                SetStatus(ConnectionState.Error, Explain(ex));
            }
            finally
            {
                transport?.Dispose();
                Info = null;
            }
            ct.WaitHandle.WaitOne(RetryDelay);
        }
    }

    private static string Explain(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "The port is in use by another program (Arduino IDE serial monitor?). Retrying…",
        FileNotFoundException => "Port not found: is the board plugged in? Retrying…",
        IOException when ex.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase) =>
            "Port not found: is the board plugged in? Retrying…",
        TimeoutException => ex.Message,
        _ => $"{ex.Message} Retrying…",
    };

    private void RunConnected(IBoardTransport transport, CancellationToken ct)
    {
        var reader = new PacketReader();
        var buffer = new byte[1024];
        var clock = Stopwatch.StartNew();
        var lastHello = Never;

        // 1. Wait for the board to answer (a Nano resets when the port opens).
        while (Info is null)
        {
            ct.ThrowIfCancellationRequested();
            if (clock.Elapsed > BootTimeout)
                throw new TimeoutException($"No answer from a Cockpit Light Bridge board on {transport.Name}. Is the firmware uploaded? Retrying…");
            if (clock.Elapsed - lastHello > HelloInterval)
            {
                transport.Write(BoardProtocol.Hello());
                lastHello = clock.Elapsed;
            }
            Receive(transport, reader, buffer);
        }

        // 2. Stream.
        var lastSent = Array.Empty<byte>();
        var lastSend = TimeSpan.Zero;
        var lastFull = Never;
        var lastAny = TimeSpan.Zero;
        var configSent = false;

        while (!ct.IsCancellationRequested)
        {
            BoardConfig? config = null;
            byte[] desired;
            var requests = new List<byte[]>();
            lock (_gate)
            {
                if (_configChanged || !configSent)
                {
                    config = _desiredConfig;
                    _configChanged = false;
                }
                desired = _desired;
                while (_requests.Count > 0) requests.Add(_requests.Dequeue());
            }

            if (config is not null)
            {
                transport.Write(BoardProtocol.Config(config));
                configSent = true;
                lastSent = Array.Empty<byte>();  // CONFIG blanks the board: resend everything
                lastFull = Never;
            }
            foreach (var r in requests) transport.Write(r);

            var now = clock.Elapsed;
            if (now - lastSend >= SendInterval)
            {
                lastSend = now;
                var full = now - lastFull >= FullRefreshInterval || lastSent.Length != desired.Length;
                var frames = full ? FullFrames(desired) : DiffFrames(lastSent, desired);
                if (full) lastFull = now;
                foreach (var f in frames)
                {
                    transport.Write(f);
                    PacketsSent++;
                }
                if (frames.Count > 0) lastAny = now;
                else if (now - lastAny >= KeepAliveInterval)
                {
                    transport.Write(BoardProtocol.KeepAlive());
                    lastAny = now;
                }
                lastSent = desired;
            }

            Receive(transport, reader, buffer);
            if (Info is not null && State != ConnectionState.Connected)
                SetStatus(ConnectionState.Connected, $"Connected on {transport.Name}");
        }
    }

    private void Receive(IBoardTransport transport, PacketReader reader, byte[] buffer)
    {
        var n = transport.Read(buffer);
        if (n <= 0) return;
        foreach (var packet in reader.Feed(buffer.AsSpan(0, n)))
        {
            switch (packet.Type)
            {
                case MessageType.Info:
                    Info = BoardProtocol.ParseInfo(packet) ?? Info;
                    break;
                case MessageType.ChainStatus:
                    ChainStatus = BoardProtocol.ParseChainStatus(packet);
                    break;
                case MessageType.Error:
                    BoardErrors++;
                    LastBoardMessage = BoardProtocol.ParseText(packet);
                    break;
                case MessageType.Text:
                    LastBoardMessage = BoardProtocol.ParseText(packet);
                    break;
            }
        }
    }

    private static List<byte[]> FullFrames(byte[] values)
    {
        var frames = new List<byte[]>();
        for (var start = 0; start < values.Length; start += BoardProtocol.MaxPayload - 2)
        {
            var len = Math.Min(BoardProtocol.MaxPayload - 2, values.Length - start);
            frames.Add(BoardProtocol.SetOutputs(start, values.AsSpan(start, len)));
        }
        return frames;
    }

    /// <summary>SET_OUTPUTS packets covering every changed output, nearby changes merged.</summary>
    public static List<byte[]> DiffFrames(byte[] previous, byte[] current)
    {
        var frames = new List<byte[]>();
        var i = 0;
        while (i < current.Length)
        {
            if (i < previous.Length && previous[i] == current[i]) { i++; continue; }
            var start = i;
            var end = i;  // last changed index
            var j = i + 1;
            while (j < current.Length && j - end <= MergeGap && j - start < BoardProtocol.MaxPayload - 2)
            {
                if (j >= previous.Length || previous[j] != current[j]) end = j;
                j++;
            }
            frames.Add(BoardProtocol.SetOutputs(start, current.AsSpan(start, end - start + 1)));
            i = end + 1;
        }
        return frames;
    }

    private static bool SameConfig(BoardConfig a, BoardConfig b) =>
        a.Flags == b.Flags && a.FailsafeMs == b.FailsafeMs && a.ClockKHz == b.ClockKHz && a.ChipsPerPort.SequenceEqual(b.ChipsPerPort);
}
