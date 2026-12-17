using System.Diagnostics;

namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Fixed-capacity in-memory ring buffer holding recent accepted fill-level readings for one device.
/// Lost on restart (costs only warm-up, never persisted data).
/// </summary>
[DebuggerDisplay("Count={Count}/{Capacity}, PendingDrop={PendingDrop}")]
public sealed class ReadingWindow
{
    public ReadingWindow(int capacity)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");

        Capacity = capacity;
    }

    public int Capacity { get; }

    public int Count => throw new NotImplementedException();

    public byte? PendingDrop { get; set; }

    public void Add(byte value)
        => throw new NotImplementedException();

    public int CopyTo(Span<byte> destination)
        => throw new NotImplementedException();

    public void Reset()
        => throw new NotImplementedException();
}
