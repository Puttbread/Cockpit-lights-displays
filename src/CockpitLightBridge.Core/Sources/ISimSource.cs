using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.Core.Sources;

public enum SourceState
{
    Stopped,
    /// <summary>Running, but no data has arrived recently (sim not running, wrong port, etc.).</summary>
    Waiting,
    /// <summary>Data is arriving.</summary>
    Receiving,
    Error,
}

public sealed record SourceStatus(SourceState State, string Message)
{
    public static readonly SourceStatus Stopped = new(SourceState.Stopped, "Not connected");
}

/// <summary>A live feed of cockpit light states from a simulator (or the built-in demo).</summary>
public interface ISimSource : IDisposable
{
    string DisplayName { get; }

    /// <summary>The current aircraft's lights and values. Replaced with a new instance when the aircraft changes.</summary>
    LightSet Lights { get; }

    SourceStatus Status { get; }

    /// <summary>Number of network packets (or demo ticks) processed since start.</summary>
    long PacketsReceived { get; }

    bool IsRunning { get; }

    void Start();

    void Stop();
}
