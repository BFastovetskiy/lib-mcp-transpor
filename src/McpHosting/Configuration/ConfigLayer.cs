using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace McpHosting.Configuration;

/// <summary>
/// Builds the final host configuration from four sources in priority order
/// (later overrides earlier): code defaults → JSON file → env → CLI.
/// </summary>
public static class ConfigLayer
{
    /// <summary>
    /// Parses arguments/env, loads the JSON file (if specified or found by auto-discovery),
    /// normalizes values, and binds <see cref="McpHostingOptions"/>.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="defaults">Code defaults (they are also the host settings: env prefix, file auto-discovery).</param>
    /// <param name="getEnvironmentVariable">Env source for tests; <c>null</c> — the process environment.</param>
    /// <param name="contentRoot">Directory for JSON file auto-discovery; <c>null</c> — <see cref="AppContext.BaseDirectory"/>.</param>
    public static McpHostingSetup Build(
        string[] args,
        McpHostingOptions defaults,
        Func<string, string?>? getEnvironmentVariable = null,
        string? contentRoot = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(defaults);

        var root = string.IsNullOrWhiteSpace(contentRoot) ? AppContext.BaseDirectory : contentRoot;
        var parse = CliEnvParser.Parse(args, defaults.EnvPrefix, getEnvironmentVariable);
        var errors = new List<string>(parse.Errors);
        var warnings = new List<string>(parse.Warnings);
        var defaultsMap = ToConfigurationDefaults(defaults);

        // --help/--version must not depend on configuration validity, but must
        // reflect the passed flags: --help --port 9000 shows 9000, not the default.
        if (parse.ShowHelp || parse.ShowVersion)
        {
            var previewOptions = ApplyOverrides(defaults, defaultsMap, parse.Settings);

            return new McpHostingSetup
            {
                Options = previewOptions,
                Configuration = new ConfigurationBuilder().Build(),
                Flattened = defaultsMap,
                Parse = parse,
                Errors = errors,
                Warnings = warnings,
            };
        }

        var configPath = ResolveConfigPath(parse, defaults, root, errors);

        var builder = new ConfigurationBuilder().SetBasePath(root);
        builder.AddInMemoryCollection(defaultsMap);

        var fileLoaded = false;
        if (configPath is not null)
        {
            builder.AddJsonFile(configPath, optional: false, reloadOnChange: false);
            fileLoaded = true;
        }

        builder.AddInMemoryCollection(parse.Settings);

        IConfiguration built;
        try
        {
            built = builder.Build();
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or IOException)
        {
            errors.Add($"Failed to load configuration{(configPath is null ? string.Empty : $" from '{configPath}'")}: {ex.Message}");
            return new McpHostingSetup
            {
                Options = defaults,
                Configuration = new ConfigurationBuilder().Build(),
                Flattened = defaultsMap,
                Parse = parse,
                ConfigFilePath = configPath,
                Errors = errors,
                Warnings = warnings,
            };
        }

        var flattened = Flatten(built);
        NormalizeTransport(flattened, errors);

        foreach (var unknown in ConfigurationSchema.FindUnknownKeys(flattened.Keys))
        {
            errors.Add(
                $"Unknown configuration key '{unknown}'. Remove it or fix the spelling " +
                $"(valid keys are listed in the McpHosting section of the documentation).");
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(flattened).Build();

        McpHostingOptions options;
        try
        {
            options = configuration.GetSection(McpHostingOptions.SectionName).Get<McpHostingOptions>() ?? defaults;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            errors.Add($"Invalid configuration value: {ex.Message}");
            options = defaults;
        }

        errors.AddRange(options.Validate());

        var tokenKey = McpHostingOptions.SectionName + ":Auth:Token";
        if (fileLoaded && options.Auth.IsEnabled && !parse.Settings.ContainsKey(tokenKey))
        {
            warnings.Add(
                $"The MCP auth token is read from the config file '{configPath}'. " +
                $"Prefer the {defaults.EnvPrefix.Trim().TrimEnd('_')}_AUTH_TOKEN environment variable " +
                "so the secret is not stored on disk.");
        }

        return new McpHostingSetup
        {
            Options = options,
            Configuration = configuration,
            Flattened = flattened,
            Parse = parse,
            ConfigFilePath = configPath,
            Errors = errors,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Converts the options model into a flat set of configuration keys (the lowest priority layer).
    /// </summary>
    public static Dictionary<string, string?> ToConfigurationDefaults(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var section = McpHostingOptions.SectionName + ":";
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [section + nameof(McpHostingOptions.ServerName)] = options.ServerName,
            [section + nameof(McpHostingOptions.EnvPrefix)] = options.EnvPrefix,
            [section + nameof(McpHostingOptions.Transport)] = TransportNames.ToCliName(options.Transport),
            [section + nameof(McpHostingOptions.Host)] = options.Host,
            [section + nameof(McpHostingOptions.Port)] = options.Port.ToString(CultureInfo.InvariantCulture),
            [section + nameof(McpHostingOptions.McpPath)] = options.McpPath,
            [section + nameof(McpHostingOptions.StatelessHttp)] = BoolValue(options.StatelessHttp),
            [section + nameof(McpHostingOptions.LogLevel)] = options.LogLevel.ToString(),
            [section + nameof(McpHostingOptions.ShutdownTimeoutSeconds)] =
                options.ShutdownTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
            [section + nameof(McpHostingOptions.AutoDiscoverConfigFile)] = BoolValue(options.AutoDiscoverConfigFile),
            [section + nameof(McpHostingOptions.ConfigFileName)] = options.ConfigFileName,
            [section + "Auth:AcceptApiKeyHeader"] = BoolValue(options.Auth.AcceptApiKeyHeader),
            [section + "Auth:RejectNonLoopbackWithoutToken"] = BoolValue(options.Auth.RejectNonLoopbackWithoutToken),
            [section + "Auth:AllowUnauthenticated"] = BoolValue(options.Auth.AllowUnauthenticated),
            [section + "Guard:RequirePostOnly"] = BoolValue(options.Guard.RequirePostOnly),
            [section + "Guard:ValidateOriginOnLoopback"] = BoolValue(options.Guard.ValidateOriginOnLoopback),
            [section + "RateLimiting:Enabled"] = BoolValue(options.RateLimiting.Enabled),
            [section + "RateLimiting:PermitLimit"] =
                options.RateLimiting.PermitLimit.ToString(CultureInfo.InvariantCulture),
            [section + "RateLimiting:WindowSeconds"] =
                options.RateLimiting.WindowSeconds.ToString(CultureInfo.InvariantCulture),
            [section + "RateLimiting:QueueLimit"] =
                options.RateLimiting.QueueLimit.ToString(CultureInfo.InvariantCulture),
            [section + "Health:Enabled"] = BoolValue(options.Health.Enabled),
            [section + "Health:Path"] = options.Health.Path,
            [section + "Health:ReadyCacheSeconds"] =
                options.Health.ReadyCacheSeconds.ToString(CultureInfo.InvariantCulture),
        };

        if (options.ServerTitle is not null)
            values[section + nameof(McpHostingOptions.ServerTitle)] = options.ServerTitle;

        if (options.ServerVersion is not null)
            values[section + nameof(McpHostingOptions.ServerVersion)] = options.ServerVersion;

        if (options.ServerInstructions is not null)
            values[section + nameof(McpHostingOptions.ServerInstructions)] = options.ServerInstructions;

        if (!string.IsNullOrWhiteSpace(options.Urls))
            values[section + nameof(McpHostingOptions.Urls)] = options.Urls;

        if (options.Auth.Token is not null)
            values[section + "Auth:Token"] = options.Auth.Token;

        for (var i = 0; i < options.Auth.ExcludedPaths.Length; i++)
            values[$"{section}Auth:ExcludedPaths:{i}"] = options.Auth.ExcludedPaths[i];

        for (var i = 0; i < options.RateLimiting.ExcludedPaths.Length; i++)
            values[$"{section}RateLimiting:ExcludedPaths:{i}"] = options.RateLimiting.ExcludedPaths[i];

        return values;
    }

    private static string? ResolveConfigPath(
        CliParseResult parse,
        McpHostingOptions defaults,
        string contentRoot,
        List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(parse.ConfigPath))
        {
            // An explicit path is treated as a regular CLI path: relative to the process current directory.
            string explicitPath;
            try
            {
                explicitPath = Path.GetFullPath(parse.ConfigPath.Trim());
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                errors.Add($"Configuration file path '{parse.ConfigPath}' is invalid: {ex.Message}");
                return null;
            }

            if (!File.Exists(explicitPath))
            {
                errors.Add($"Configuration file '{explicitPath}' was not found.");
                return null;
            }

            return explicitPath;
        }

        if (defaults.AutoDiscoverConfigFile)
        {
            // Auto-discovery is limited to the assembly directory, not an arbitrary client cwd.
            string candidate;
            try
            {
                candidate = Path.GetFullPath(defaults.ConfigFileName, contentRoot);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                errors.Add($"Configuration file name '{defaults.ConfigFileName}' is invalid: {ex.Message}");
                return null;
            }

            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// Applies CLI/env settings on top of the defaults without loading JSON or validating the schema:
    /// help must reflect the passed flags but must not fail because of a broken config file.
    /// </summary>
    private static McpHostingOptions ApplyOverrides(
        McpHostingOptions defaults,
        Dictionary<string, string?> defaultsMap,
        IReadOnlyDictionary<string, string?> overrides)
    {
        var merged = new Dictionary<string, string?>(defaultsMap, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in overrides)
            merged[key] = value;

        NormalizeTransport(merged, []);

        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(merged).Build();
            return configuration.GetSection(McpHostingOptions.SectionName).Get<McpHostingOptions>() ?? defaults;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            return defaults;
        }
    }

    private static Dictionary<string, string?> Flatten(IConfiguration configuration)
    {
        var flattened = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in configuration.AsEnumerable())
        {
            // AsEnumerable also returns section container keys (McpHosting:Auth) with a null value.
            // Binding and schema validation need leaves only.
            if (pair.Value is null)
                continue;

            flattened[pair.Key] = pair.Value;
        }

        return flattened;
    }

    private static void NormalizeTransport(Dictionary<string, string?> flattened, List<string> errors)
    {
        var key = McpHostingOptions.SectionName + ":Transport";
        if (!flattened.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return;

        if (TransportNames.TryParse(raw, out var transport))
        {
            // ConfigurationBinder is guaranteed to understand enum names ("Stdio"/"Http").
            flattened[key] = transport.ToString();
        }
        else
        {
            errors.Add($"Invalid value '{raw}' for '{key}'. Expected 'stdio' or 'http'.");
        }
    }

    private static string BoolValue(bool value) => value ? "true" : "false";
}
