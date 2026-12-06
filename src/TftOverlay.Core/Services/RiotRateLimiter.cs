namespace TftOverlay.Core.Services;

public sealed class RiotRateLimiter
{
    private readonly int _shortLimit;
    private readonly TimeSpan _shortWindow;
    private readonly int _longLimit;
    private readonly TimeSpan _longWindow;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    private readonly SemaphoreSlim _mutex = new(1, 1);
    private readonly Queue<DateTimeOffset> _shortTimestamps = new();
    private readonly Queue<DateTimeOffset> _longTimestamps = new();
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;

    public RiotRateLimiter(
        int shortLimit = 18,
        TimeSpan? shortWindow = null,
        int longLimit = 90,
        TimeSpan? longWindow = null,
        Func<DateTimeOffset>? utcNow = null,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _shortLimit = Math.Max(1, shortLimit);
        _shortWindow = shortWindow ?? TimeSpan.FromMilliseconds(1050);
        _longLimit = Math.Max(_shortLimit, longLimit);
        _longWindow = longWindow ?? TimeSpan.FromSeconds(121);
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _delayAsync = delayAsync ?? ((d, ct) => Task.Delay(d, ct));
    }

    public async Task WaitTurnAsync(CancellationToken ct = default)
    {
        await _mutex.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var now = _utcNow();

                if (_blockedUntil > now)
                {
                    await _delayAsync(_blockedUntil - now, ct).ConfigureAwait(false);
                    continue;
                }

                Prune(_shortTimestamps, now - _shortWindow);
                Prune(_longTimestamps, now - _longWindow);

                TimeSpan? waitDuration = null;

                if (_shortTimestamps.Count >= _shortLimit)
                {
                    var oldestShort = _shortTimestamps.Peek();
                    var d = (oldestShort + _shortWindow) - now;
                    if (d > TimeSpan.Zero) waitDuration = d;
                }

                if (_longTimestamps.Count >= _longLimit)
                {
                    var oldestLong = _longTimestamps.Peek();
                    var d = (oldestLong + _longWindow) - now;
                    if (d > TimeSpan.Zero && (!waitDuration.HasValue || d > waitDuration.Value))
                    {
                        waitDuration = d;
                    }
                }

                if (waitDuration.HasValue && waitDuration.Value > TimeSpan.Zero)
                {
                    await _delayAsync(waitDuration.Value + TimeSpan.FromMilliseconds(15), ct).ConfigureAwait(false);
                    continue;
                }

                var stamp = _utcNow();
                _shortTimestamps.Enqueue(stamp);
                _longTimestamps.Enqueue(stamp);
                return;
            }
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task NotifyRetryAfterAsync(TimeSpan retryAfter, CancellationToken ct = default)
    {
        if (retryAfter <= TimeSpan.Zero) retryAfter = TimeSpan.FromSeconds(2);
        await _mutex.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var candidate = _utcNow() + retryAfter;
            if (candidate > _blockedUntil)
            {
                _blockedUntil = candidate;
            }
        }
        finally
        {
            _mutex.Release();
        }
    }

    private static void Prune(Queue<DateTimeOffset> queue, DateTimeOffset cutoff)
    {
        while (queue.Count > 0 && queue.Peek() <= cutoff)
        {
            queue.Dequeue();
        }
    }
}
