using System.Text.RegularExpressions;
using McpHosting.Observability;
using Prometheus;

namespace McpHosting.Prometheus;

/// <summary>
/// Optional telemetry adapter: publishes tool calls in Prometheus format.
/// <list type="bullet">
/// <item><c>{prefix}_tool_calls_total{tool,status}</c> — number of calls;</item>
/// <item><c>{prefix}_tool_errors_total{tool}</c> — number of errors;</item>
/// <item><c>{prefix}_tool_call_duration_seconds{tool}</c> — duration histogram.</item>
/// </list>
/// </summary>
public sealed partial class PrometheusToolCallObserver : IToolCallObserver
{
    private const string SuccessStatus = "success";
    private const string ErrorStatus = "error";

    private readonly Counter _calls;
    private readonly Counter _errors;
    private readonly Histogram _duration;

    /// <summary>Creates an observer in the global Prometheus registry.</summary>
    public PrometheusToolCallObserver(string metricPrefix = "mcp")
        : this(Metrics.DefaultRegistry, metricPrefix)
    {
    }

    /// <summary>Creates an observer in the specified registry (test isolation, multiple servers in one process).</summary>
    public PrometheusToolCallObserver(CollectorRegistry registry, string metricPrefix = "mcp")
    {
        ArgumentNullException.ThrowIfNull(registry);

        Registry = registry;
        var prefix = NormalizePrefix(metricPrefix);
        var factory = Metrics.WithCustomRegistry(registry);

        _calls = factory.CreateCounter(
            $"{prefix}_tool_calls_total",
            "Total number of MCP tool calls.",
            ["tool", "status"]);

        _errors = factory.CreateCounter(
            $"{prefix}_tool_errors_total",
            "Number of MCP tool calls that failed.",
            ["tool"]);

        _duration = factory.CreateHistogram(
            $"{prefix}_tool_call_duration_seconds",
            "MCP tool call duration in seconds.",
            ["tool"]);
    }

    /// <summary>Registry that the metrics are written to (for export via <c>/metrics</c>).</summary>
    public CollectorRegistry Registry { get; }

    /// <inheritdoc />
    public void OnToolCall(string toolName, TimeSpan elapsed, bool success, Exception? error = null)
    {
        var tool = NormalizeTool(toolName);

        _calls.WithLabels(tool, success ? SuccessStatus : ErrorStatus).Inc();

        if (!success)
            _errors.WithLabels(tool).Inc();

        _duration.WithLabels(tool).Observe(elapsed.TotalSeconds);
    }

    private static string NormalizeTool(string? tool) =>
        string.IsNullOrWhiteSpace(tool) ? "unknown" : tool;

    private static string NormalizePrefix(string? prefix)
    {
        var value = string.IsNullOrWhiteSpace(prefix) ? "mcp" : prefix.Trim();

        if (!MetricPrefixRegex().IsMatch(value))
        {
            throw new ArgumentException(
                $"Metric prefix '{value}' must match [a-zA-Z_][a-zA-Z0-9_]*.", nameof(prefix));
        }

        return value;
    }

    [GeneratedRegex("^[a-zA-Z_][a-zA-Z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex MetricPrefixRegex();
}
