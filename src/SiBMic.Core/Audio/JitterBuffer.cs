using SiBMic.Core.Logging;

namespace SiBMic.Core.Audio;

public sealed class JitterBufferOptions
{
    /// <summary>Сколько ждать «дырку» в последовательности, прежде чем пропустить потерянный пакет.</summary>
    public int HoldMilliseconds { get; init; } = 60;

    /// <summary>Сколько аудио накопить перед стартом воспроизведения (сглаживание старта).</summary>
    public int PrebufferMilliseconds { get; init; } = 120;

    /// <summary>Скорость PCM-потока в байтах/с (48000 Гц × 16 бит × 1 канал = 96000).</summary>
    public int BytesPerSecond { get; init; } = 96000;

    public int MaxPendingPackets { get; init; } = 500;

    public int PumpIntervalMilliseconds { get; init; } = 5;

    /// <summary>Для юнит-тестов можно отключить таймер и вызывать Pump() вручную.</summary>
    public bool AutoPump { get; init; } = true;
}

public readonly record struct JitterStatistics(
    long Received,
    long Delivered,
    long Lost,
    long Duplicate,
    long Late,
    long Reordered,
    long Dropped,
    int Pending,
    int BufferedMilliseconds)
{
    public static JitterStatistics Empty => new(0, 0, 0, 0, 0, 0, 0, 0, 0);
}

/// <summary>
/// Небольшой reorder-буфер: восстанавливает порядок UDP-пакетов, отбрасывает
/// дубликаты/опоздавшие пакеты и считает потери. Готовые кадры отдаёт в onPacket.
/// </summary>
public sealed class JitterBuffer : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<uint, Entry> _pending = new();
    private readonly Action<byte[]> _onPacket;
    private readonly JitterBufferOptions _options;
    private readonly SiBMic.Core.Logging.ILogSink? _log;
    private readonly Func<long> _clock;
    private readonly Timer? _timer;

    private uint _lastDelivered;
    private bool _hasDelivered;
    private uint _highestSeen;
    private bool _hasHighestSeen;
    private bool _disposed;

    private long _received;
    private long _delivered;
    private long _lost;
    private long _duplicate;
    private long _late;
    private long _reordered;
    private long _dropped;
    private long _lostSinceLog;
    private long _lastLossLogTicks;
    private int _consecutiveLate;
    private const int ResyncAfterLatePackets = 100;

    public JitterBuffer(
        Action<byte[]> onPacket,
        JitterBufferOptions? options = null,
        SiBMic.Core.Logging.ILogSink? log = null,
        Func<long>? clockMilliseconds = null)
    {
        _onPacket = onPacket ?? throw new ArgumentNullException(nameof(onPacket));
        _options = options ?? new JitterBufferOptions();
        _log = log;
        _clock = clockMilliseconds ?? (() => Environment.TickCount64);

        if (_options.AutoPump)
        {
            int period = Math.Max(1, _options.PumpIntervalMilliseconds);
            _timer = new Timer(_ => SafePump(), null, period, period);
        }
    }

    public void Add(uint sequence, byte[] payload)
    {
        if (payload is null || payload.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _received++;

            if (_hasDelivered && !IsForward(sequence))
            {
                if (sequence == _lastDelivered)
                {
                    _duplicate++;
                    _consecutiveLate++;
                    return;
                }

                _late++;
                _consecutiveLate++;

                if (_consecutiveLate < ResyncAfterLatePackets)
                {
                    return;
                }

                // Похоже, отправитель перезапустил нумерацию: начинаем поток заново.
                _log.Info("Нумерация пакетов сброшена отправителем — jitter-буфер пересинхронизирован.");
                _pending.Clear();
                _hasDelivered = false;
                _hasHighestSeen = false;
                _consecutiveLate = 0;
            }
            else
            {
                _consecutiveLate = 0;
            }

            if (_pending.ContainsKey(sequence))
            {
                _duplicate++;
                return;
            }

            if (_pending.Count >= Math.Max(1, _options.MaxPendingPackets))
            {
                _dropped++;
                return;
            }

            if (!_hasHighestSeen)
            {
                _highestSeen = sequence;
                _hasHighestSeen = true;
            }
            else if (unchecked((int)(sequence - _highestSeen)) < 0)
            {
                _reordered++;
            }
            else
            {
                _highestSeen = sequence;
            }

            _pending[sequence] = new Entry(payload, _clock());
        }
    }

    public void Pump()
    {
        List<byte[]>? ready = null;

        lock (_gate)
        {
            if (_disposed || _pending.Count == 0)
            {
                return;
            }

            if (_hasDelivered)
            {
                DropStaleLocked();
            }

            if (_pending.Count == 0)
            {
                return;
            }

            // Старт потока: копим небольшой пребуфер, иначе каждая дырка будет слышна.
            if (!_hasDelivered)
            {
                long oldestArrival = long.MaxValue;
                long bytes = 0;
                foreach (var entry in _pending.Values)
                {
                    oldestArrival = Math.Min(oldestArrival, entry.ArrivalMs);
                    bytes += entry.Data.Length;
                }

                long bufferedMs = _options.BytesPerSecond > 0
                    ? bytes * 1000 / _options.BytesPerSecond
                    : 0;

                bool enough = bufferedMs >= Math.Max(0, _options.PrebufferMilliseconds);
                bool waitedTooLong = _clock() - oldestArrival >= 400;

                if (!enough && !waitedTooLong)
                {
                    return;
                }

                uint firstSeq = 0;
                long earliest = long.MaxValue;
                foreach (var pair in _pending)
                {
                    if (pair.Value.ArrivalMs < earliest)
                    {
                        earliest = pair.Value.ArrivalMs;
                        firstSeq = pair.Key;
                    }
                }

                if (!_pending.TryGetValue(firstSeq, out var first))
                {
                    return;
                }

                _pending.Remove(firstSeq);
                _lastDelivered = firstSeq;
                _hasDelivered = true;
                _delivered++;
                (ready ??= new List<byte[]>()).Add(first.Data);
            }

            while (true)
            {
                uint next = unchecked(_lastDelivered + 1);
                if (_pending.TryGetValue(next, out var entry))
                {
                    _pending.Remove(next);
                    _lastDelivered = next;
                    _delivered++;
                    (ready ??= new List<byte[]>()).Add(entry.Data);
                    continue;
                }

                if (_pending.Count == 0)
                {
                    break;
                }

                // Есть разрыв. Ждём hold-интервал, затем прыгаем к ближайшему пакету.
                long now = _clock();
                long oldest = long.MaxValue;
                foreach (var pending in _pending.Values)
                {
                    oldest = Math.Min(oldest, pending.ArrivalMs);
                }

                if (now - oldest < _options.HoldMilliseconds)
                {
                    break;
                }

                uint bestSequence = 0;
                uint bestDistance = uint.MaxValue;
                bool found = false;

                foreach (var pair in _pending)
                {
                    if (!IsForward(pair.Key))
                    {
                        continue;
                    }

                    uint distance = unchecked(pair.Key - _lastDelivered);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestSequence = pair.Key;
                        found = true;
                    }
                }

                if (!found)
                {
                    break;
                }

                if (!_pending.Remove(bestSequence, out var chosen))
                {
                    break;
                }

                long lost = (long)bestDistance - 1;
                _lost += lost;
                _lostSinceLog += lost;
                _lastDelivered = bestSequence;
                _delivered++;
                (ready ??= new List<byte[]>()).Add(chosen.Data);
                break;
            }
        }

        if (ready is null)
        {
            return;
        }

        LogLossIfNeeded();

        foreach (var payload in ready)
        {
            if (payload.Length == 0)
            {
                continue;
            }

            try
            {
                _onPacket(payload);
            }
            catch (Exception ex)
            {
                _log.Error("Ошибка вывода аудиокадра: " + ex.Message);
            }
        }
    }

    public JitterStatistics GetStatistics()
    {
        lock (_gate)
        {
            long bytes = 0;
            int pendingMs = 0;
            foreach (var entry in _pending.Values)
            {
                bytes += entry.Data.Length;
            }

            if (_options.BytesPerSecond > 0)
            {
                pendingMs = (int)Math.Min(int.MaxValue, bytes * 1000 / _options.BytesPerSecond);
            }

            return new JitterStatistics(
                _received, _delivered, _lost, _duplicate, _late, _reordered, _dropped,
                _pending.Count, pendingMs);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _pending.Clear();
            _consecutiveLate = 0;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _pending.Clear();
        }

        _timer?.Dispose();
    }

    private void SafePump()
    {
        try
        {
            Pump();
        }
        catch (Exception ex)
        {
            _log.Error("Ошибка jitter-буфера: " + ex.Message);
        }
    }

    private void LogLossIfNeeded()
    {
        long lost = Interlocked.Exchange(ref _lostSinceLog, 0);
        if (lost <= 0)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastLossLogTicks) < 2000)
        {
            return;
        }

        Interlocked.Exchange(ref _lastLossLogTicks, now);
        _log.Warn($"Jitter-буфер: пропущено {lost} пакет(ов) — вероятны потери в сети.");
    }

    private void DropStaleLocked()
    {
        List<uint>? stale = null;
        foreach (uint sequence in _pending.Keys)
        {
            if (!IsForward(sequence))
            {
                (stale ??= new List<uint>()).Add(sequence);
            }
        }

        if (stale is null)
        {
            return;
        }

        foreach (uint sequence in stale)
        {
            _pending.Remove(sequence);
            _late++;
        }
    }

    private bool IsForward(uint sequence) => unchecked((int)(sequence - _lastDelivered)) > 0;

    private readonly record struct Entry(byte[] Data, long ArrivalMs);
}
