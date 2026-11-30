using McpHosting.Configuration;
using McpHosting.Http.Health;

namespace McpHosting.Tests.Http;

public class ReadinessProbeTests
{
    [Fact]
    public async Task NoChecks_IsAlwaysReady()
    {
        var probe = new ReadinessProbe([], new HealthOptions());

        var result = await probe.CheckAsync(CancellationToken.None);

        Assert.True(result.IsReady);
    }

    [Fact]
    public async Task CachesResultWithinWindow()
    {
        var time = new ManualTimeProvider();
        var check = new CountingCheck(ReadinessResult.Ready);
        var probe = new ReadinessProbe([check], new HealthOptions { ReadyCacheSeconds = 15 }, time);

        await probe.CheckAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(10));
        await probe.CheckAsync(CancellationToken.None);

        Assert.Equal(1, check.Calls);
    }

    [Fact]
    public async Task RefreshesAfterCacheExpires()
    {
        var time = new ManualTimeProvider();
        var check = new CountingCheck(ReadinessResult.Ready);
        var probe = new ReadinessProbe([check], new HealthOptions { ReadyCacheSeconds = 15 }, time);

        await probe.CheckAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(16));
        await probe.CheckAsync(CancellationToken.None);

        Assert.Equal(2, check.Calls);
    }

    [Fact]
    public async Task ZeroCacheDuration_AlwaysCallsCheck()
    {
        var check = new CountingCheck(ReadinessResult.Ready);
        var probe = new ReadinessProbe([check], new HealthOptions { ReadyCacheSeconds = 0 });

        await probe.CheckAsync(CancellationToken.None);
        await probe.CheckAsync(CancellationToken.None);

        Assert.Equal(2, check.Calls);
    }

    [Fact]
    public async Task FailedCheck_ReportsNotReadyWithDescription()
    {
        var check = new CountingCheck(new ReadinessResult(false, "database is down"));
        var probe = new ReadinessProbe([check], new HealthOptions());

        var result = await probe.CheckAsync(CancellationToken.None);

        Assert.False(result.IsReady);
        Assert.Equal("database is down", result.Description);
    }

    [Fact]
    public async Task ThrowingCheck_IsReportedAsNotReady()
    {
        var probe = new ReadinessProbe([new ThrowingCheck()], new HealthOptions());

        var result = await probe.CheckAsync(CancellationToken.None);

        Assert.False(result.IsReady);
        Assert.Contains("boom", result.Description, StringComparison.Ordinal);
    }

    private sealed class CountingCheck(ReadinessResult result) : IReadinessCheck
    {
        public int Calls { get; private set; }

        public Task<ReadinessResult> CheckAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class ThrowingCheck : IReadinessCheck
    {
        public Task<ReadinessResult> CheckAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}
