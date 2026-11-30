using System.Text;
using McpHosting.Prometheus;
using Prometheus;

namespace McpHosting.Tests.Prometheus;

public class PrometheusToolCallObserverTests
{
    [Fact]
    public async Task ExportsCallsErrorsAndDuration()
    {
        var registry = new CollectorRegistry();
        var observer = new PrometheusToolCallObserver(registry, "test");

        observer.OnToolCall("Echo", TimeSpan.FromMilliseconds(15), success: true);
        observer.OnToolCall("Echo", TimeSpan.FromMilliseconds(30), success: false, new InvalidOperationException("boom"));

        var exposition = await ExportAsync(registry);

        Assert.Contains("test_tool_calls_total", exposition, StringComparison.Ordinal);
        Assert.Contains("tool=\"Echo\"", exposition, StringComparison.Ordinal);
        Assert.Contains("status=\"success\"", exposition, StringComparison.Ordinal);
        Assert.Contains("status=\"error\"", exposition, StringComparison.Ordinal);
        Assert.Contains("test_tool_errors_total", exposition, StringComparison.Ordinal);
        Assert.Contains("test_tool_call_duration_seconds_count", exposition, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BlankToolName_IsNormalizedToUnknown()
    {
        var registry = new CollectorRegistry();
        var observer = new PrometheusToolCallObserver(registry, "test");

        observer.OnToolCall("  ", TimeSpan.FromMilliseconds(1), success: true);

        var exposition = await ExportAsync(registry);

        Assert.Contains("tool=\"unknown\"", exposition, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidPrefix_IsRejected()
    {
        var registry = new CollectorRegistry();

        foreach (var prefix in new[] { "bad prefix", "1starts-with-digit", "has-dash" })
            Assert.Throws<ArgumentException>(() => new PrometheusToolCallObserver(registry, prefix));
    }

    [Fact]
    public async Task DefaultPrefix_IsMcp()
    {
        var registry = new CollectorRegistry();
        var observer = new PrometheusToolCallObserver(registry);

        observer.OnToolCall("Echo", TimeSpan.FromMilliseconds(1), success: true);

        var exposition = await ExportAsync(registry);

        Assert.Contains("mcp_tool_calls_total", exposition, StringComparison.Ordinal);
        Assert.Same(registry, observer.Registry);
    }

    private static async Task<string> ExportAsync(CollectorRegistry registry)
    {
        using var stream = new MemoryStream();
        await registry.CollectAndExportAsTextAsync(stream, CancellationToken.None);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
