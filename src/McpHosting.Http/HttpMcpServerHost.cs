using McpHosting.Configuration;
using McpHosting.Http.Guard;
using McpHosting.Http.Health;
using McpHosting.Http.RateLimiting;
using McpHosting.Http.Security;
using McpHosting.Identity;
using McpHosting.Logging;
using McpHosting.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;
using System.Threading.RateLimiting;

namespace McpHosting.Http;

/// <summary>
/// HTTP transport factory for <see cref="McpHost.Create"/>: wires up ASP.NET Core
/// and Streamable HTTP without infecting the core with a dependency on the web stack.
/// </summary>
public sealed class HttpTransportFactory : IMcpTransportFactory
{
    /// <inheritdoc />
    public IMcpServerHost Create(McpHostingSetup setup) => new HttpMcpServerHost(setup);
}

/// <summary>
/// Streamable HTTP host: Kestrel, endpoint guard, bearer authentication, health,
/// rate limiting, tool call observers, and the MCP SDK.
/// </summary>
internal sealed class HttpMcpServerHost : IMcpServerHost
{
    private readonly McpHostingSetup _setup;
    private readonly WebApplicationBuilder _builder;
    private readonly IMcpServerBuilder _mcp;
    private readonly List<(string Path, RequestDelegate Handler)> _extraEndpoints = [];

    public HttpMcpServerHost(McpHostingSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        _setup = setup;

        _builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            // Arguments have already been parsed by the library: ASP.NET does not need to parse them again.
            Args = Array.Empty<string>(),
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = Environments.Production,
        });

        StderrLogging.Configure(_builder.Logging, setup.Options.LogLevel);
        _builder.Configuration.AddInMemoryCollection(setup.Flattened);
        _builder.WebHost.UseUrls(setup.Options.EffectiveListenUrl);
        _builder.Services.Configure<HostOptions>(host =>
            host.ShutdownTimeout = TimeSpan.FromSeconds(setup.Options.ShutdownTimeoutSeconds));

        _builder.Services.AddSingleton(provider => new ReadinessProbe(
            provider.GetServices<IReadinessCheck>(),
            setup.Options.Health,
            TimeProvider.System));

        if (setup.Options.RateLimiting.Enabled)
            ConfigureRateLimiting(setup);

        _mcp = _builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = ServerIdentity.Create(setup.Options);
                options.ServerInstructions = setup.Options.ServerInstructions;
            })
            .WithHttpTransport(http => http.Stateless = setup.Options.StatelessHttp)
            .WithToolCallObservers();
    }

    public IServiceCollection Services => _builder.Services;

    public ConfigurationManager Configuration => _builder.Configuration;

    public IMcpServerBuilder Mcp => _mcp;

    /// <summary>Additional GET endpoint (for example, /metrics); registered before MapMcp.</summary>
    public void MapGet(string path, RequestDelegate handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(handler);

        if (!path.StartsWith('/'))
        {
            throw new ArgumentException(
                $"HTTP endpoint path must start with '/', got '{path}'.", nameof(path));
        }

        if (IsReservedPath(path))
        {
            throw new InvalidOperationException(
                $"HTTP endpoint '{path}' conflicts with the MCP endpoint '{_setup.Options.McpPath}' or health endpoints.");
        }

        if (_extraEndpoints.Any(endpoint => string.Equals(endpoint.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"HTTP endpoint '{path}' is already registered.");
        }

        _extraEndpoints.Add((path, handler));
    }

    private bool IsReservedPath(string path)
    {
        var options = _setup.Options;

        if (Overlaps(path, options.McpPath))
            return true;

        return options.Health.Enabled && Overlaps(path, options.Health.Path);
    }

    private static bool Overlaps(string path, string other) =>
        IsSameOrUnder(path, other) || IsSameOrUnder(other, path);

    private static bool IsSameOrUnder(string path, string prefix)
    {
        if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase))
            return true;

        if (prefix == "/")
            return path.StartsWith('/');

        return path.StartsWith(prefix.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var options = _setup.Options;

        var securityErrors = StartupSecurityPolicy.Validate(options);
        if (securityErrors.Count > 0)
        {
            foreach (var error in securityErrors)
                Console.Error.WriteLine($"{options.ServerName}: error: {error}");

            return 4;
        }

        foreach (var warning in StartupSecurityPolicy.Warnings(options))
            Console.Error.WriteLine($"{options.ServerName}: warning: {warning}");

        var app = _builder.Build();

        var validateOrigin = options.Guard.ValidateOriginOnLoopback &&
                             LoopbackProbe.IsLoopbackBind(options.EffectiveListenUrl);

        if (options.RateLimiting.Enabled)
            app.UseRateLimiter();

        app.UseMiddleware<McpEndpointGuardMiddleware>(
            options.McpPath,
            options.Guard.RequirePostOnly,
            validateOrigin);

        if (options.Auth.IsEnabled)
            app.UseMiddleware<BearerAuthMiddleware>(options);

        app.MapHealthEndpoints(options.Health, options.ServerName);

        foreach (var (path, handler) in _extraEndpoints)
            app.MapGet(path, handler);

        app.MapMcp(options.McpPath);

        // The readiness message is printed after Kestrel actually starts:
        // tests and external supervisors use it as the "port is open" signal.
        app.Lifetime.ApplicationStarted.Register(() =>
            Console.Error.WriteLine(
                $"{options.ServerName}: HTTP transport listening on {options.EffectiveListenUrl}{options.McpPath} " +
                $"(stateless={options.StatelessHttp}, auth={(options.Auth.IsEnabled ? "bearer" : "disabled")})"));

        await app.RunAsync(cancellationToken);
        return 0;
    }

    private void ConfigureRateLimiting(McpHostingSetup setup)
    {
        var options = setup.Options;

        _builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsExcludedFromRateLimiting(context.Request.Path, options)
                    ? RateLimitPartition.GetNoLimiter("unprotected")
                    : RateLimitSetup.CreatePartition(context, options.RateLimiting, options.Auth.AcceptApiKeyHeader));

            limiter.OnRejected = async (context, token) =>
            {
                context.HttpContext.Response.Headers.RetryAfter =
                    options.RateLimiting.WindowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

                if (!context.HttpContext.Response.HasStarted)
                {
                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await context.HttpContext.Response.WriteAsync("Too Many Requests", token);
                }
            };
        });
    }

    private static bool IsExcludedFromRateLimiting(PathString path, McpHostingOptions options)
    {
        if (options.Health.Enabled && path.StartsWithSegments(options.Health.Path))
            return true;

        foreach (var excluded in options.RateLimiting.ExcludedPaths)
        {
            if (path.StartsWithSegments(excluded))
                return true;
        }

        return false;
    }
}
