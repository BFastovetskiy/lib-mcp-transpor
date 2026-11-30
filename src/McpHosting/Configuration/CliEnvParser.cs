using System.Globalization;
using Microsoft.Extensions.Logging;

namespace McpHosting.Configuration;

/// <summary>
/// Result of parsing the CLI and environment variables. Settings are represented as flat configuration keys
/// (<c>McpHosting:Auth:Token</c>, etc.) and are fed into <c>IConfiguration</c>
/// as a layer above the JSON file but below command-line arguments.
/// </summary>
public sealed record CliParseResult
{
    /// <summary>Combined env and CLI settings (CLI overrides env).</summary>
    public required IReadOnlyDictionary<string, string?> Settings { get; init; }

    /// <summary>Path to the JSON configuration file; <c>null</c> — no file specified.</summary>
    public string? ConfigPath { get; init; }

    /// <summary>Positional arguments not recognized by the parser (for example, the project root path).</summary>
    public IReadOnlyList<string> PositionalArgs { get; init; } = [];

    /// <summary>Help output was requested (<c>-h</c>/<c>--help</c>).</summary>
    public bool ShowHelp { get; init; }

    /// <summary>Version output was requested (<c>-v</c>/<c>--version</c>).</summary>
    public bool ShowVersion { get; init; }

    /// <summary>Fatal parse errors; server startup is impossible when the list is non-empty.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Non-critical warnings (an invalid env value was ignored, etc.).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary><c>true</c> when there are fatal parse errors.</summary>
    public bool HasErrors => Errors.Count > 0;
}

/// <summary>
/// Parses command-line arguments and environment variables with the prefix
/// (<c>MCP_TRANSPORT</c>, <c>MCP_PORT</c>, <c>MCP_AUTH_TOKEN</c>, …).
/// </summary>
/// <remarks>
/// Rules:
/// <list type="bullet">
/// <item>both forms are supported: <c>--flag value</c> and <c>--flag=value</c>;</item>
/// <item>CLI overrides env, env overrides the defaults;</item>
/// <item>unknown flags are ignored (MCP clients mix in their own arguments);</item>
/// <item>an invalid env value produces a warning and falls back to the default; an invalid CLI value is an error;</item>
/// <item>secret values never appear in error or warning messages.</item>
/// </list>
/// </remarks>
public static class CliEnvParser
{
    private const string TransportFlag = "--transport";
    private const string HostFlag = "--host";
    private const string PortFlag = "--port";
    private const string UrlsFlag = "--urls";
    private const string AuthTokenFlag = "--auth-token";
    private const string AllowUnauthenticatedFlag = "--allow-unauthenticated";
    private const string StatelessFlag = "--stateless";
    private const string StatefulFlag = "--stateful";
    private const string LogFlag = "--log";
    private const string ConfigFlag = "--config";
    private const string HttpFlag = "--http";
    private const string StdioFlag = "--stdio";

    private enum EnvValueKind
    {
        Text,
        Secret,
        Bool,
        Int,
        Port,
        LogLevel,
        Transport,
    }

    private static readonly (string Suffix, string Key, EnvValueKind Kind)[] EnvironmentMap =
    [
        ("TRANSPORT", "Transport", EnvValueKind.Transport),
        ("HOST", "Host", EnvValueKind.Text),
        ("PORT", "Port", EnvValueKind.Port),
        ("URLS", "Urls", EnvValueKind.Text),
        ("AUTH_TOKEN", "Auth:Token", EnvValueKind.Secret),
        ("ALLOW_UNAUTHENTICATED", "Auth:AllowUnauthenticated", EnvValueKind.Bool),
        ("STATELESS", "StatelessHttp", EnvValueKind.Bool),
        ("LOG", "LogLevel", EnvValueKind.LogLevel),
        ("SHUTDOWN_TIMEOUT_SECONDS", "ShutdownTimeoutSeconds", EnvValueKind.Int),
        ("RATE_LIMIT_ENABLED", "RateLimiting:Enabled", EnvValueKind.Bool),
        ("RATE_LIMIT_PERMIT", "RateLimiting:PermitLimit", EnvValueKind.Int),
        ("RATE_LIMIT_WINDOW_SECONDS", "RateLimiting:WindowSeconds", EnvValueKind.Int),
        ("HEALTH_READY_CACHE_SECONDS", "Health:ReadyCacheSeconds", EnvValueKind.Int),
    ];

    /// <summary>
    /// Parses arguments and the environment.
    /// </summary>
    /// <param name="args">Command-line arguments (without the executable name).</param>
    /// <param name="envPrefix">Environment variable prefix, for example <c>MCP</c>.</param>
    /// <param name="getEnvironmentVariable">
    /// Environment variable source; <c>null</c> — <see cref="Environment.GetEnvironmentVariable(string)"/>.
    /// The parameter exists for testability.
    /// </param>
    public static CliParseResult Parse(
        string[] args,
        string envPrefix = "MCP",
        Func<string, string?>? getEnvironmentVariable = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrWhiteSpace(envPrefix);

        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var warnings = new List<string>();
        var positional = new List<string>();

        var environment = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        var configPath = ApplyEnvironment(envPrefix, environment, settings, warnings);

        var showHelp = false;
        var showVersion = false;
        ParseArguments(args, settings, errors, positional, ref configPath, ref showHelp, ref showVersion);

        return new CliParseResult
        {
            Settings = settings,
            ConfigPath = configPath,
            PositionalArgs = positional,
            ShowHelp = showHelp,
            ShowVersion = showVersion,
            Errors = errors,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Canonical configuration key for an environment variable (for example,
    /// <c>MCP_AUTH_TOKEN</c> → <c>McpHosting:Auth:Token</c>). Returns <c>null</c> for unknown suffixes.
    /// </summary>
    public static string? MapEnvironmentKey(string suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);

        foreach (var (knownSuffix, key, _) in EnvironmentMap)
        {
            if (string.Equals(knownSuffix, suffix, StringComparison.OrdinalIgnoreCase))
                return McpHostingOptions.SectionName + ":" + key;
        }

        return null;
    }

    /// <summary>Parses a log level, supporting short aliases (<c>warn</c>, <c>info</c>, …).</summary>
    public static bool TryParseLogLevel(string? value, out LogLevel level)
    {
        level = LogLevel.Warning;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        switch (value.Trim().ToLowerInvariant())
        {
            case "warn":
                level = LogLevel.Warning;
                return true;
            case "info":
                level = LogLevel.Information;
                return true;
            case "err":
            case "error":
                level = LogLevel.Error;
                return true;
            case "fatal":
            case "crit":
            case "critical":
                level = LogLevel.Critical;
                return true;
            case "off":
                level = LogLevel.None;
                return true;
        }

        if (Enum.TryParse<LogLevel>(value.Trim(), ignoreCase: true, out level) && Enum.IsDefined(level))
            return true;

        level = LogLevel.Warning;
        return false;
    }

    private static string? ApplyEnvironment(
        string envPrefix,
        Func<string, string?> getEnvironmentVariable,
        Dictionary<string, string?> settings,
        List<string> warnings)
    {
        var prefix = envPrefix.Trim().TrimEnd('_');
        var section = McpHostingOptions.SectionName + ":";
        string? configPath = null;

        var rawConfig = getEnvironmentVariable(prefix + "_CONFIG");
        if (!string.IsNullOrWhiteSpace(rawConfig))
            configPath = rawConfig.Trim();

        foreach (var (suffix, key, kind) in EnvironmentMap)
        {
            var variable = prefix + "_" + suffix;
            var raw = getEnvironmentVariable(variable);
            if (raw is null)
                continue;

            var value = raw.Trim();
            if (value.Length == 0)
            {
                warnings.Add($"{variable} is empty; ignored.");
                continue;
            }

            if (!TryNormalize(kind, value, out var normalized))
            {
                warnings.Add($"{variable} has invalid value; ignored. {InvalidValueHint(kind)}");
                continue;
            }

            settings[section + key] = normalized;
        }

        return configPath;
    }

    private static void ParseArguments(
        string[] args,
        Dictionary<string, string?> settings,
        List<string> errors,
        List<string> positional,
        ref string? configPath,
        ref bool showHelp,
        ref bool showVersion)
    {
        var section = McpHostingOptions.SectionName + ":";

        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];

            if (argument is "-h" or "--help")
            {
                showHelp = true;
                continue;
            }

            if (argument is "-v" or "--version")
            {
                showVersion = true;
                continue;
            }

            if (argument is HttpFlag)
            {
                settings[section + "Transport"] = TransportNames.Http;
                continue;
            }

            if (argument is StdioFlag)
            {
                settings[section + "Transport"] = TransportNames.Stdio;
                continue;
            }

            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                if (argument.Length > 0 && argument[0] == '-')
                    continue; // unknown short flag — ignore it

                positional.Add(argument);
                continue;
            }

            // Split "--flag=value" into the name and the inline value.
            string? inline = null;
            var equals = argument.IndexOf('=', StringComparison.Ordinal);
            if (equals > 2)
            {
                inline = argument[(equals + 1)..];
                argument = argument[..equals];
            }

            switch (argument)
            {
                case TransportFlag:
                {
                    if (!TryTakeValue(args, ref i, argument, inline, errors, out var raw))
                        break;

                    if (TransportNames.TryParse(raw, out var transport))
                        settings[section + "Transport"] = TransportNames.ToCliName(transport);
                    else
                        errors.Add($"Invalid {TransportFlag} value '{raw}'. Expected 'stdio' or 'http'.");

                    break;
                }

                case HostFlag:
                {
                    if (TryTakeValue(args, ref i, argument, inline, errors, out var value))
                        settings[section + "Host"] = value;
                    break;
                }

                case PortFlag:
                {
                    if (!TryTakeValue(args, ref i, argument, inline, errors, out var raw))
                        break;

                    if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) &&
                        port is >= 3000 and <= 65535)
                    {
                        settings[section + "Port"] = port.ToString(CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        errors.Add($"Invalid {PortFlag} value '{raw}'. Expected an integer in range 3000..65535.");
                    }

                    break;
                }

                case UrlsFlag:
                {
                    if (TryTakeValue(args, ref i, argument, inline, errors, out var value))
                        settings[section + "Urls"] = value;
                    break;
                }

                case AuthTokenFlag:
                {
                    // Secret: the value is not logged and is not validated by content.
                    if (TryTakeValue(args, ref i, argument, inline, errors, out var value))
                        settings[section + "Auth:Token"] = value;
                    break;
                }

                case AllowUnauthenticatedFlag:
                {
                    if (TryParseBoolFlag(argument, inline, flagValue: true, errors, out var enabled))
                        settings[section + "Auth:AllowUnauthenticated"] = BoolValue(enabled);
                    break;
                }

                case StatelessFlag:
                {
                    if (TryParseBoolFlag(argument, inline, flagValue: true, errors, out var stateless))
                        settings[section + "StatelessHttp"] = BoolValue(stateless);
                    break;
                }

                case StatefulFlag:
                {
                    if (TryParseBoolFlag(argument, inline, flagValue: true, errors, out var stateful))
                        settings[section + "StatelessHttp"] = BoolValue(!stateful);
                    break;
                }

                case LogFlag:
                {
                    if (!TryTakeValue(args, ref i, argument, inline, errors, out var raw))
                        break;

                    if (TryParseLogLevel(raw, out var level))
                        settings[section + "LogLevel"] = level.ToString();
                    else
                        errors.Add($"Invalid {LogFlag} value '{raw}'. Expected Debug|Information|Warning|Error|Critical|None.");

                    break;
                }

                case ConfigFlag:
                {
                    if (TryTakeValue(args, ref i, argument, inline, errors, out var value))
                        configPath = value;
                    break;
                }

                default:
                    // Ignore an unknown long flag without guessing its arity:
                    // the next token, if it does not start with '-', becomes a positional argument.
                    break;
            }
        }
    }

    private static bool TryTakeValue(
        string[] args,
        ref int index,
        string flag,
        string? inline,
        List<string> errors,
        out string value)
    {
        value = string.Empty;

        if (inline is not null)
        {
            if (inline.Length == 0)
            {
                errors.Add($"{flag} requires a non-empty value.");
                return false;
            }

            value = inline;
            return true;
        }

        if (index + 1 >= args.Length)
        {
            errors.Add($"{flag} requires a value.");
            return false;
        }

        var next = args[index + 1];
        if (next.Length > 0 && next[0] == '-')
        {
            errors.Add($"{flag} requires a value.");
            return false;
        }

        index++;
        value = next;

        if (value.Length == 0)
        {
            errors.Add($"{flag} requires a non-empty value.");
            return false;
        }

        return true;
    }

    private static bool TryParseBoolFlag(
        string flag,
        string? inline,
        bool flagValue,
        List<string> errors,
        out bool value)
    {
        if (inline is null)
        {
            value = flagValue;
            return true;
        }

        switch (inline.Trim().ToLowerInvariant())
        {
            case "true" or "1" or "yes" or "on":
                value = true;
                return true;
            case "false" or "0" or "no" or "off":
                value = false;
                return true;
            default:
                errors.Add($"Invalid {flag} value '{inline}'. Expected true or false.");
                value = false;
                return false;
        }
    }

    private static string BoolValue(bool value) => value ? "true" : "false";

    private static bool TryNormalize(EnvValueKind kind, string value, out string normalized)
    {
        normalized = value;

        switch (kind)
        {
            case EnvValueKind.Text:
            case EnvValueKind.Secret:
                return true;

            case EnvValueKind.Bool:
            {
                switch (value.ToLowerInvariant())
                {
                    case "true" or "1" or "yes" or "on":
                        normalized = "true";
                        return true;
                    case "false" or "0" or "no" or "off":
                        normalized = "false";
                        return true;
                    default:
                        return false;
                }
            }

            case EnvValueKind.Int:
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                    return false;

                normalized = number.ToString(CultureInfo.InvariantCulture);
                return true;

            case EnvValueKind.Port:
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) ||
                    port is < 3000 or > 65535)
                {
                    return false;
                }

                normalized = port.ToString(CultureInfo.InvariantCulture);
                return true;

            case EnvValueKind.LogLevel:
                if (!TryParseLogLevel(value, out var level))
                    return false;

                normalized = level.ToString();
                return true;

            case EnvValueKind.Transport:
                if (!TransportNames.TryParse(value, out var transport))
                    return false;

                normalized = TransportNames.ToCliName(transport);
                return true;

            default:
                return false;
        }
    }

    private static string InvalidValueHint(EnvValueKind kind) => kind switch
    {
        EnvValueKind.Bool => "Expected true|false.",
        EnvValueKind.Int => "Expected an integer.",
        EnvValueKind.Port => "Expected an integer in range 3000..65535.",
        EnvValueKind.LogLevel => "Expected Debug|Information|Warning|Error|Critical|None.",
        EnvValueKind.Transport => "Expected stdio|http (aliases: streamable-http, http-stream).",
        _ => string.Empty,
    };
}
