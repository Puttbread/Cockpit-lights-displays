using System.Net;
using System.Net.Sockets;
using CockpitLightBridge.Core.Sources.DcsBios;

namespace CockpitLightBridge.SimEmulator;

/// <summary>
/// Pretends to be DCS with DCS-BIOS: sends export frames for an aircraft from a control
/// reference folder, with its lights switching on and off and dimmers sweeping.
/// </summary>
public sealed class DcsBiosEmitter
{
    private readonly IReadOnlyList<DcsBiosLightBinding> _bindings;
    private readonly DcsBiosControlReference _reference;
    private readonly string _aircraft;
    private readonly IPEndPoint _target;
    private readonly Dictionary<ushort, ushort> _words = new();
    private readonly Random _random = new(42);

    public DcsBiosEmitter(string jsonFolder, string aircraft, IPEndPoint target)
    {
        _reference = new DcsBiosControlReference(jsonFolder);
        _bindings = _reference.LoadAircraft(aircraft, includeLightLevels: true);
        if (_bindings.Count == 0)
            throw new InvalidOperationException($"No lights found for aircraft '{aircraft}' in {jsonFolder}");
        _aircraft = aircraft;
        _target = target;
        foreach (var b in _bindings) _words[(ushort)b.Address] = 0;
    }

    public IReadOnlyList<DcsBiosLightBinding> Bindings => _bindings;

    /// <summary>Optional fixed values for tests: light id → raw value. Lights not listed animate.</summary>
    public IDictionary<string, int> FixedValues { get; } = new Dictionary<string, int>();

    public void Run(CancellationToken ct, int framesPerSecond = 30, Action<string>? log = null)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        if (IsMulticast(_target.Address))
        {
            udp.MulticastLoopback = true;
            udp.Ttl = 1;
        }

        byte counter = 0;
        var tick = 0;
        log?.Invoke($"Sending DCS-BIOS frames for {_aircraft} ({_bindings.Count} lights) to {_target}. Ctrl+C to stop.");

        while (!ct.IsCancellationRequested)
        {
            Animate(tick++, framesPerSecond);
            var writes = DcsBiosFrameWriter.EncodeString((ushort)_reference.AircraftNameAddress, _aircraft, _reference.AircraftNameLength)
                .Concat(_words);
            var frame = DcsBiosFrameWriter.BuildFrame(writes, counter++);
            udp.Send(frame, frame.Length, _target);
            if (ct.WaitHandle.WaitOne(1000 / framesPerSecond)) break;
        }
    }

    private void Animate(int tick, int fps)
    {
        var seconds = tick / (double)fps;
        foreach (var b in _bindings)
        {
            int value;
            if (FixedValues.TryGetValue(b.Light.Id, out var fixedValue))
            {
                value = fixedValue;
            }
            else if (b.Light.IsDimmable)
            {
                value = (int)((Math.Sin(seconds * 0.5 + b.Address) * 0.5 + 0.5) * b.Light.MaxValue);
            }
            else
            {
                // Each lamp flips at random, on average every few seconds.
                var current = (_words[(ushort)b.Address] & b.Mask) >> b.ShiftBy;
                value = _random.NextDouble() < 1.0 / (fps * 3) ? 1 - current : current;
            }
            var word = _words[(ushort)b.Address];
            word = (ushort)((word & ~b.Mask) | ((value << b.ShiftBy) & b.Mask));
            _words[(ushort)b.Address] = word;
        }
    }

    private static bool IsMulticast(IPAddress address) => address.GetAddressBytes()[0] is >= 224 and <= 239;
}
