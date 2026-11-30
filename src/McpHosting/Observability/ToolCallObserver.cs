using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpHosting.Observability;

/// <summary>
/// Observer for MCP tool calls. Implementations must not throw:
/// a telemetry failure must not break a tool call.
/// </summary>
public interface IToolCallObserver
{
    /// <summary>Called after the tool completes (successfully or with an error).</summary>
    /// <param name="toolName">Name of the called tool.</param>
    /// <param name="elapsed">Execution duration.</param>
    /// <param name="success">The tool completed without an error.</param>
    /// <param name="error">Exception if the call failed.</param>
    void OnToolCall(string toolName, TimeSpan elapsed, bool success, Exception? error = null);
}

/// <summary>No-op observer: used when telemetry is not configured.</summary>
public sealed class NoopToolCallObserver : IToolCallObserver
{
    /// <summary>The single no-op instance.</summary>
    public static NoopToolCallObserver Instance { get; } = new();

    private NoopToolCallObserver()
    {
    }

    /// <inheritdoc />
    public void OnToolCall(string toolName, TimeSpan elapsed, bool success, Exception? error = null)
    {
    }
}

/// <summary>Broadcasts the event to multiple observers; a failure of one does not affect the others.</summary>
public sealed class CompositeToolCallObserver : IToolCallObserver
{
    private readonly IReadOnlyList<IToolCallObserver> _observers;

    /// <summary>Creates a composite observer.</summary>
    public CompositeToolCallObserver(IEnumerable<IToolCallObserver> observers)
    {
        ArgumentNullException.ThrowIfNull(observers);
        _observers = observers.ToArray();
    }

    /// <inheritdoc />
    public void OnToolCall(string toolName, TimeSpan elapsed, bool success, Exception? error = null)
    {
        foreach (var observer in _observers)
        {
            try
            {
                observer.OnToolCall(toolName, elapsed, success, error);
            }
            catch (Exception)
            {
                // Telemetry must not break a tool call.
            }
        }
    }
}

/// <summary>
/// Hooks observers into the MCP server via the SDK request filter: measures the duration
/// and result of each <c>tools/call</c> without manual wiring in every tool.
/// </summary>
public static class ToolCallObservabilityExtensions
{
    /// <summary>Adds a <c>tools/call</c> filter that notifies all <see cref="IToolCallObserver"/> instances.</summary>
    public static IMcpServerBuilder WithToolCallObservers(this IMcpServerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithRequestFilters(filters => filters.AddCallToolFilter(ToolCallObserverFilter.Wrap));
    }
}

internal static class ToolCallObserverFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (request, cancellationToken) =>
        {
            var observers = request.Server.Services?.GetServices<IToolCallObserver>();
            if (observers is null)
                return await next(request, cancellationToken);

            var toolName = string.IsNullOrWhiteSpace(request.Params?.Name) ? "unknown" : request.Params.Name;
            var started = Stopwatch.GetTimestamp();

            try
            {
                var result = await next(request, cancellationToken);
                Notify(observers, toolName, Stopwatch.GetElapsedTime(started), success: result.IsError != true, error: null);
                return result;
            }
            catch (Exception exception)
            {
                Notify(observers, toolName, Stopwatch.GetElapsedTime(started), success: false, error: exception);
                throw;
            }
        };
    }

    private static void Notify(
        IEnumerable<IToolCallObserver> observers,
        string toolName,
        TimeSpan elapsed,
        bool success,
        Exception? error)
    {
        foreach (var observer in observers)
        {
            try
            {
                observer.OnToolCall(toolName, elapsed, success, error);
            }
            catch (Exception)
            {
                // Telemetry must not break a tool call.
            }
        }
    }
}
