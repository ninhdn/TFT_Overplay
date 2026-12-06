using TftOverlay.Core.Services;

namespace TftOverlay.Tests;

public sealed class RiotRateLimiterTests
{
    [Fact]
    public async Task WaitTurnAsync_EnforcesShortAndLongWindowWithoutRealSleep()
    {
        var clock = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var delays = new List<TimeSpan>();

        var limiter = new RiotRateLimiter(
            shortLimit: 2,
            shortWindow: TimeSpan.FromSeconds(1),
            longLimit: 4,
            longWindow: TimeSpan.FromSeconds(60),
            utcNow: () => clock,
            delayAsync: (ts, _) =>
            {
                delays.Add(ts);
                clock += ts;
                return Task.CompletedTask;
            });

        await limiter.WaitTurnAsync(); // t=0 (1/2 short, 1/4 long)
        await limiter.WaitTurnAsync(); // t=0 (2/2 short, 2/4 long)
        await limiter.WaitTurnAsync(); // waits > 1s
        await limiter.WaitTurnAsync(); // t~1.015 (4/4 long)
        await limiter.WaitTurnAsync(); // hits long window limit (~59s)

        Assert.Equal(2, delays.Count);
        Assert.True(delays[0] >= TimeSpan.FromSeconds(1));
        Assert.True(delays[1] >= TimeSpan.FromSeconds(50));
    }

    [Fact]
    public async Task NotifyRetryAfterAsync_BlocksUntilRetryAfterElapses()
    {
        var clock = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var waited = TimeSpan.Zero;

        var limiter = new RiotRateLimiter(
            utcNow: () => clock,
            delayAsync: (ts, _) =>
            {
                waited += ts;
                clock += ts;
                return Task.CompletedTask;
            });

        await limiter.NotifyRetryAfterAsync(TimeSpan.FromSeconds(5));
        await limiter.WaitTurnAsync();

        Assert.True(waited >= TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task WaitTurnAsync_HonorsCancellationToken()
    {
        var limiter = new RiotRateLimiter();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.WaitTurnAsync(cts.Token));
    }
}
