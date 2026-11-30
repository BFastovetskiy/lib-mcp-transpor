using System.Text;

namespace McpHosting.Configuration;

/// <summary>
/// Generates the <c>--help</c> text from the options model: the same set of flags and environment
/// variables for every server built on the library.
/// </summary>
public static class UsageText
{
    /// <summary>
    /// Builds the help text. Defaults and the env prefix come from <paramref name="options"/>,
    /// so the help always matches the actual host behavior.
    /// </summary>
    public static string Build(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var prefix = options.EnvPrefix.Trim().TrimEnd('_');
        var builder = new StringBuilder();

        builder.AppendLine(options.ServerTitle is { Length: > 0 }
            ? $"{options.ServerName} — {options.ServerTitle}"
            : $"{options.ServerName} — MCP server");
        builder.AppendLine();
        builder.AppendLine($"Usage: {options.ServerName} [options] [positional args...]");
        builder.AppendLine();
        builder.AppendLine("Options:");
        AppendOption(builder, "--transport stdio|http", $"transport mode (default: {TransportNames.ToCliName(options.Transport)}; env {prefix}_TRANSPORT)");
        AppendOption(builder, "--http | --stdio", "shortcut for --transport http / --transport stdio");
        AppendOption(builder, "--host <name>", $"HTTP bind host (default: {options.Host}; env {prefix}_HOST)");
        AppendOption(builder, "--port <num>", $"HTTP bind port, 3000..65535 (default: {options.Port}; env {prefix}_PORT)");
        AppendOption(builder, "--urls <url>", $"full listen URL, overrides --host/--port (env {prefix}_URLS)");
        AppendOption(builder, "--auth-token <token>", $"HTTP: require 'Authorization: Bearer <token>' (env {prefix}_AUTH_TOKEN)");
        AppendOption(builder, "--allow-unauthenticated", "HTTP: allow a non-loopback bind without a token (unsafe)");
        AppendOption(
            builder,
            "--stateful | --stateless",
            $"HTTP: MCP session tracking (default: {(options.StatelessHttp ? "stateless" : "stateful")}; env {prefix}_STATELESS)");
        AppendOption(builder, "--log <level>", $"minimum log level (default: {options.LogLevel}; env {prefix}_LOG)");
        AppendOption(builder, "--config <path>", $"JSON config file (env {prefix}_CONFIG)");
        AppendOption(builder, "-h, --help", "show this help and exit");
        AppendOption(builder, "-v, --version", "show version and exit");
        builder.AppendLine();
        builder.AppendLine("Precedence: CLI > environment > JSON config file > built-in defaults.");
        builder.AppendLine("All logs go to stderr; stdout is reserved for the MCP JSON-RPC stream in stdio mode.");
        builder.AppendLine();
        builder.AppendLine($"HTTP endpoint: {options.EffectiveListenUrl}{options.McpPath}");

        if (options.Auth.IsEnabled)
            builder.AppendLine("HTTP auth: bearer token required (X-Api-Key accepted: " +
                               (options.Auth.AcceptApiKeyHeader ? "yes" : "no") + ")");
        else
            builder.AppendLine("HTTP auth: disabled");

        return builder.ToString();
    }

    private static void AppendOption(StringBuilder builder, string syntax, string description)
    {
        const int syntaxWidth = 26;
        builder.Append("  ").Append(syntax);

        if (syntax.Length >= syntaxWidth)
        {
            builder.AppendLine();
            builder.Append(' ', 2 + syntaxWidth);
        }
        else
        {
            builder.Append(' ', syntaxWidth - syntax.Length);
        }

        builder.AppendLine(description);
    }
}
