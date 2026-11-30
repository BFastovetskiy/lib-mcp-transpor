using Microsoft.Extensions.Logging;

namespace McpHosting.Logging;

/// <summary>
/// The only allowed logging scheme for the MCP server: all records go to stderr,
/// stdout stays reserved for JSON-RPC. The configuration is applied by the library, and the consumer does not duplicate it.
/// </summary>
public static class StderrLogging
{
    /// <summary>
    /// Routes all logs to stderr and sets the minimum level.
    /// </summary>
    /// <param name="logging">Logging builder of the host application.</param>
    /// <param name="minimumLevel">Minimum level; the library's strict default is Warning.</param>
    public static void Configure(ILoggingBuilder logging, LogLevel minimumLevel)
    {
        ArgumentNullException.ThrowIfNull(logging);

        logging.ClearProviders();
        logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        logging.SetMinimumLevel(minimumLevel);
    }
}
