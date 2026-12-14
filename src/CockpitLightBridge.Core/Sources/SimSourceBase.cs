using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources;

/// <summary>
/// Runs a source's receive loop on its own background thread and handles start/stop.
/// The UI polls <see cref="Lights"/>, <see cref="Status"/> and <see cref="PacketsReceived"/>
/// on a timer, so derived classes only have to write values and update the status.
/// </summary>
public abstract class SimSourceBase : ISimSource
{
    private readonly object _gate = new();
    private Thread? _thread;
    private CancellationTokenSource? _cts;
    private LightSet _lights = LightSet.Empty();
    private SourceStatus _status = SourceStatus.Stopped;
    private long _packets;

    public abstract string DisplayName { get; }

    public LightSet Lights => Volatile.Read(ref _lights);

    public SourceStatus Status => Volatile.Read(ref _status);

    public long PacketsReceived => Interlocked.Read(ref _packets);

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start()
    {
        lock (_gate)
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();
            Interlocked.Exchange(ref _packets, 0);
            var token = _cts.Token;
            _thread = new Thread(() => RunSafely(token))
            {
                IsBackground = true,
                Name = $"{GetType().Name} receive loop",
            };
            _thread.Start();
        }
    }

    public void Stop()
    {
        Thread? thread;
        lock (_gate)
        {
            thread = _thread;
            if (thread is null) return;
            _cts?.Cancel();
            OnStopRequested();
            _thread = null;
        }

        thread.Join(TimeSpan.FromSeconds(3));
        _cts?.Dispose();
        _cts = null;
        SetStatus(SourceStatus.Stopped);
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    /// <summary>The receive loop. Return when <paramref name="cancellationToken"/> is cancelled.</summary>
    protected abstract void Run(CancellationToken cancellationToken);

    /// <summary>Called from <see cref="Stop"/> before waiting for the thread, e.g. to close a socket
    /// so a blocking receive returns straight away.</summary>
    protected virtual void OnStopRequested() { }

    protected void SetStatus(SourceState state, string message) => SetStatus(new SourceStatus(state, message));

    protected void SetStatus(SourceStatus status) => Volatile.Write(ref _status, status);

    protected void PublishLights(LightSet lights) => Volatile.Write(ref _lights, lights);

    protected void CountPacket() => Interlocked.Increment(ref _packets);

    private void RunSafely(CancellationToken token)
    {
        try
        {
            Run(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (token.IsCancellationRequested)
        {
            // Closing the socket during Stop() can surface as an exception; that's expected.
            _ = ex;
        }
        catch (Exception ex)
        {
            SetStatus(SourceState.Error, ex.Message);
        }
    }
}
