using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Logging;

/// <summary>
/// A Serilog sink that keeps only the most recent <see cref="Capacity" /> rendered log lines in
/// memory. Used to feed <c>adb-log.txt</c> in a diagnostics bundle without re-reading the rolling
/// log file from disk.
/// </summary>
public sealed class RingBufferLogSink : ILogEventSink
{
    private const int DefaultCapacity = 500;

    private readonly object _gate = new();
    private readonly Queue<string> _lines;

    /// <summary>Creates a sink retaining at most <paramref name="capacity" /> lines (500 by default).</summary>
    public RingBufferLogSink(int capacity = DefaultCapacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
        }

        Capacity = capacity;
        _lines = new Queue<string>(capacity);
    }

    /// <summary>The maximum number of lines retained.</summary>
    public int Capacity { get; }

    /// <inheritdoc />
    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        var line = Format(logEvent);
        lock (_gate)
        {
            _lines.Enqueue(line);
            while (_lines.Count > Capacity)
            {
                _lines.Dequeue();
            }
        }
    }

    /// <summary>The lines currently retained, oldest first.</summary>
    public IReadOnlyList<string> GetLines()
    {
        lock (_gate)
        {
            return [.. _lines];
        }
    }

    private static string Format(LogEvent logEvent) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{logEvent.Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{logEvent.Level}] {logEvent.RenderMessage(CultureInfo.InvariantCulture)}");
}
