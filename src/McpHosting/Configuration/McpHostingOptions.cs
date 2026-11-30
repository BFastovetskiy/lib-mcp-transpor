using System.Net;
using Microsoft.Extensions.Logging;

namespace McpHosting.Configuration;

/// <summary>
/// The single settings model of the MCP host. Bound from the <c>McpHosting</c> section
/// (JSON/env/CLI) and defines strict, safe defaults.
/// </summary>
/// <remarks>
/// Source priority: code defaults → JSON (<c>--config</c>) → env (<c>&lt;PREFIX&gt;_…</c>) → CLI.
/// Fields marked as a "host setting" (<see cref="EnvPrefix"/>, <see cref="AutoDiscoverConfigFile"/>,
/// <see cref="ConfigFileName"/>) are usually set in code and are not overridden from the file.
/// </remarks>
public sealed class McpHostingOptions
{
    /// <summary>Name of the configuration section the options are bound from.</summary>
    public const string SectionName = "McpHosting";

    /// <summary>Server name in the <c>Implementation</c> of the MCP handshake. Required field.</summary>
    public required string ServerName { get; set; } = "mcp-server";

    /// <summary>Human-readable server title (optional).</summary>
    public string? ServerTitle { get; set; }

    /// <summary>Server version; <c>null</c> — take it from the assembly attributes.</summary>
    public string? ServerVersion { get; set; }

    /// <summary>Server instructions passed to the client during initialization.</summary>
    public string? ServerInstructions { get; set; }

    /// <summary>Host setting: environment variable prefix (<c>MCP_TRANSPORT</c>, <c>MCP_PORT</c>, …).</summary>
    public string EnvPrefix { get; set; } = "MCP";

    /// <summary>Default transport. The strict default is stdio.</summary>
    public TransportKind Transport { get; set; } = TransportKind.Stdio;

    /// <summary>HTTP: bind address. The strict default is loopback only.</summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>HTTP: bind port (3000..65535).</summary>
    public int Port { get; set; } = 5000;

    /// <summary>HTTP: full listen URL; overrides <see cref="Host"/> and <see cref="Port"/>.</summary>
    public string? Urls { get; set; }

    /// <summary>MCP endpoint path. The canonical value is <c>/mcp</c>.</summary>
    public string McpPath { get; set; } = "/mcp";

    /// <summary>HTTP: do not keep MCP sessions (stateless). Enabled by default — maximum client compatibility.</summary>
    public bool StatelessHttp { get; set; } = true;

    /// <summary>Minimum log level. The strict default is <see cref="LogLevel.Warning"/>.</summary>
    public LogLevel LogLevel { get; set; } = LogLevel.Warning;

    /// <summary>Graceful shutdown timeout, seconds.</summary>
    public int ShutdownTimeoutSeconds { get; set; } = 10;

    /// <summary>Host setting: look for <see cref="ConfigFileName"/> next to the assembly without an explicit <c>--config</c>.</summary>
    public bool AutoDiscoverConfigFile { get; set; }

    /// <summary>Host setting: configuration file name for auto-discovery.</summary>
    public string ConfigFileName { get; set; } = "mcp.config.json";

    /// <summary>HTTP authentication settings.</summary>
    public AuthOptions Auth { get; set; } = new();

    /// <summary>Guard settings for the HTTP surface (method, Origin).</summary>
    public GuardOptions Guard { get; set; } = new();

    /// <summary>Rate limiting settings.</summary>
    public RateLimitOptions RateLimiting { get; set; } = new();

    /// <summary>Health endpoint settings.</summary>
    public HealthOptions Health { get; set; } = new();

    /// <summary>
    /// Effective listen URL for HTTP mode: <see cref="Urls"/> if set,
    /// otherwise <c>http://{Host}:{Port}</c> (an IPv6 literal is wrapped in square brackets).
    /// </summary>
    public string EffectiveListenUrl
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Urls))
                return Urls.Trim().TrimEnd('/');

            var host = Host.Trim();
            if (host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('['))
                host = $"[{host}]";

            return $"http://{host}:{Port}";
        }
    }

    /// <summary>
    /// Validates settings consistency. Returns a list of errors with option paths;
    /// an empty list means the configuration is valid. Called at host startup before the transport is brought up.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(ServerName))
            errors.Add($"{SectionName}:{nameof(ServerName)} must not be empty.");

        if (string.IsNullOrWhiteSpace(EnvPrefix))
            errors.Add($"{SectionName}:{nameof(EnvPrefix)} must not be empty.");

        if (string.IsNullOrWhiteSpace(Host))
            errors.Add($"{SectionName}:{nameof(Host)} must not be empty.");
        else if (!IsValidHost(Host))
            errors.Add($"{SectionName}:{nameof(Host)} is not a valid host name or IP address: '{Host}'.");

        if (Port is < 3000 or > 65535)
            errors.Add($"{SectionName}:{nameof(Port)} must be in range 3000..65535, got {Port}.");

        if (!string.IsNullOrWhiteSpace(Urls))
        {
            if (!Uri.TryCreate(Urls, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                errors.Add($"{SectionName}:{nameof(Urls)} must be an absolute http/https URL, got '{Urls}'.");
            }
            else
            {
                // Kestrel ignores the path in a listen URL — an explicit error is better than silently losing part of the address.
                if (uri.AbsolutePath is not ("" or "/"))
                    errors.Add($"{SectionName}:{nameof(Urls)} must not contain a path, got '{uri.AbsolutePath}'.");

                if (!string.IsNullOrEmpty(uri.Query))
                    errors.Add($"{SectionName}:{nameof(Urls)} must not contain a query string.");

                if (!string.IsNullOrEmpty(uri.Fragment))
                    errors.Add($"{SectionName}:{nameof(Urls)} must not contain a fragment.");

                if (!uri.IsDefaultPort && uri.Port < 3000)
                    errors.Add($"{SectionName}:{nameof(Urls)} port must be in range 3000..65535, got {uri.Port}.");
            }
        }

        if (!McpPath.StartsWith('/'))
            errors.Add($"{SectionName}:{nameof(McpPath)} must start with '/', got '{McpPath}'.");

        if (McpPath.Length > 1 && McpPath.EndsWith('/'))
            errors.Add($"{SectionName}:{nameof(McpPath)} must not end with '/', got '{McpPath}'.");

        if (ShutdownTimeoutSeconds is < 1 or > 300)
            errors.Add($"{SectionName}:{nameof(ShutdownTimeoutSeconds)} must be in range 1..300, got {ShutdownTimeoutSeconds}.");

        if (!Enum.IsDefined(LogLevel))
            errors.Add($"{SectionName}:{nameof(LogLevel)} has undefined value '{LogLevel}'.");

        if (AutoDiscoverConfigFile)
        {
            if (string.IsNullOrWhiteSpace(ConfigFileName))
            {
                errors.Add($"{SectionName}:{nameof(ConfigFileName)} must be set when {nameof(AutoDiscoverConfigFile)} is true.");
            }
            else if (ConfigFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                     ConfigFileName.Contains('/') ||
                     ConfigFileName.Contains('\\'))
            {
                errors.Add(
                    $"{SectionName}:{nameof(ConfigFileName)} must be a file name without directory separators, got '{ConfigFileName}'.");
            }
        }

        errors.AddRange(Auth.Validate());
        errors.AddRange(RateLimiting.Validate());
        errors.AddRange(Health.Validate());
        errors.AddRange(ValidateEndpointTopology());

        return errors;
    }

    /// <summary>
    /// Verifies that the MCP endpoint does not overlap the health paths and is not excluded
    /// from authentication/rate limiting: such a configuration either breaks routing
    /// or silently disables protection.
    /// </summary>
    private IEnumerable<string> ValidateEndpointTopology()
    {
        if (Health.Enabled && Overlaps(McpPath, Health.Path))
        {
            yield return
                $"{SectionName}:{nameof(McpPath)} must not overlap with {nameof(Health)}:{nameof(HealthOptions.Path)} " +
                $"('{Health.Path}').";
        }

        foreach (var excluded in Auth.ExcludedPaths)
        {
            if (Overlaps(excluded, McpPath))
            {
                yield return
                    $"{SectionName}:Auth:{nameof(AuthOptions.ExcludedPaths)} entry '{excluded}' " +
                    $"must not cover the MCP endpoint '{McpPath}'.";
            }
        }

        foreach (var excluded in RateLimiting.ExcludedPaths)
        {
            if (Overlaps(excluded, McpPath))
            {
                yield return
                    $"{SectionName}:RateLimiting:{nameof(RateLimitOptions.ExcludedPaths)} entry '{excluded}' " +
                    $"must not cover the MCP endpoint '{McpPath}'.";
            }
        }
    }

    private static bool Overlaps(string path, string other) =>
        IsSameOrUnder(path, other) || IsSameOrUnder(other, path);

    private static bool IsSameOrUnder(string path, string prefix)
    {
        if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase))
            return true;

        if (prefix == "/")
            return path.StartsWith('/');

        var normalized = prefix.TrimEnd('/');
        return path.StartsWith(normalized + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidHost(string host)
    {
        var value = host.Trim();

        if (value is "*" or "+")
            return true;

        if (value.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        var bare = value.StartsWith('[') && value.EndsWith(']') ? value[1..^1] : value;

        return IPAddress.TryParse(bare, out _) || Uri.CheckHostName(bare) != UriHostNameType.Unknown;
    }
}
