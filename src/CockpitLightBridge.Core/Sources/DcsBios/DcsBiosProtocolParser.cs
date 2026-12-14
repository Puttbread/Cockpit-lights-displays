namespace CockpitLightBridge.Core.Sources.DcsBios;

/// <summary>
/// Parses the DCS-BIOS export stream.
/// <para>
/// Each update starts with the sync sequence 0x55 0x55 0x55 0x55, followed by write blocks:
/// <c>[address:uint16 LE][length:uint16 LE][data: length bytes, as uint16 LE words]</c>.
/// A write to address 0xFFFE is always the last write of an update ("update complete").
/// </para>
/// This mirrors the state machine in the official DCS-BIOS Arduino library, so it
/// resynchronises the same way if a packet is lost.
/// </summary>
public sealed class DcsBiosProtocolParser
{
    public const ushort EndOfUpdateAddress = 0xFFFE;

    private enum State { WaitForSync, AddressLow, AddressHigh, CountLow, CountHigh, DataLow, DataHigh }

    private State _state = State.WaitForSync;
    private int _syncByteCount;
    private ushort _address;
    private ushort _count;
    private ushort _data;

    /// <summary>Raised for every 16-bit word written: (address, value).</summary>
    public event Action<ushort, ushort>? Write;

    /// <summary>Raised when the end-of-update write (address 0xFFFE) arrives.</summary>
    public event Action? UpdateComplete;

    public void Reset()
    {
        _state = State.WaitForSync;
        _syncByteCount = 0;
    }

    public void Process(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes) ProcessByte(b);
    }

    public void ProcessByte(byte c)
    {
        switch (_state)
        {
            case State.WaitForSync:
                break;

            case State.AddressLow:
                _address = c;
                _state = State.AddressHigh;
                break;

            case State.AddressHigh:
                _address = (ushort)(_address | (c << 8));
                _state = _address != 0x5555 ? State.CountLow : State.WaitForSync;
                break;

            case State.CountLow:
                _count = c;
                _state = State.CountHigh;
                break;

            case State.CountHigh:
                _count = (ushort)(_count | (c << 8));
                _state = State.DataLow;
                break;

            case State.DataLow:
                _data = c;
                _count--;
                _state = State.DataHigh;
                break;

            case State.DataHigh:
                _data = (ushort)(_data | (c << 8));
                _count--;
                Write?.Invoke(_address, _data);
                if (_address == EndOfUpdateAddress) UpdateComplete?.Invoke();
                _address += 2;
                _state = _count == 0 ? State.AddressLow : State.DataLow;
                break;
        }

        if (c == 0x55) _syncByteCount++;
        else _syncByteCount = 0;

        if (_syncByteCount == 4)
        {
            _state = State.AddressLow;
            _syncByteCount = 0;
        }
    }
}
