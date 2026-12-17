using System.Diagnostics;

namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Fixed-capacity in-memory ring buffer holding recent accepted fill-level readings for one device.
/// Lost on restart (costs only warm-up, never persisted data).
/// </summary>
[DebuggerDisplay("Count={Count}/{Capacity}, PendingDrop={PendingDrop}")]
public sealed class ReadingWindow
{
    private readonly byte[] _buffer;
    private int _start;
    private int _count;

    public ReadingWindow(int capacity)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");

        Capacity = capacity;
        _buffer = new byte[capacity];
    }

    public int Capacity { get; }

    public int Count => _count;

    public byte? PendingDrop { get; set; }

    public void Add(byte value)
    {
        if (_count < Capacity)
        {
            _buffer[(_start + _count) % Capacity] = value;
            _count++;
        }
        else
        {
            _buffer[_start] = value;
            _start = (_start + 1) % Capacity;
        }
    }

    public int CopyTo(Span<byte> destination)
    {
        if (destination.Length < _count)
            throw new ArgumentException("Destination span is shorter than the number of samples in the window.", nameof(destination));

        for (var i = 0; i < _count; i++)
        {
            destination[i] = _buffer[(_start + i) % Capacity];
        }

        return _count;
    }

    public void Reset()
    {
        _start = 0;
        _count = 0;
        PendingDrop = null;
    }
}
