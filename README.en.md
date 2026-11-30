# McpHosting

**Russian version:** [README.md](README.md)

A hosting library for MCP servers on .NET 10: a single way to run stdio or Streamable HTTP without
duplicating transport plumbing, configuration, and HTTP surface protection in every server.

## Features

- **Two transports** — stdio (default) and Streamable HTTP, selected via CLI/env/JSON.
- **stdout invariant** — in stdio mode stdout belongs to JSON-RPC; all logs are forced to stderr.
- **Predictable configuration precedence** — CLI → env → JSON → code defaults.
- **Secure HTTP defaults** — loopback binding, mandatory token for external interfaces,
  timing-safe comparison, endpoint guard, Origin allow-list.
- **Operations** — health/live/ready, rate limiting, graceful shutdown, tool call observers.
- **Customization** — access to `McpServerOptions` after the library configuration.

## Requirements

- .NET 10 SDK (build) / .NET 10 runtime (run).
- The HTTP transport uses the `Microsoft.AspNetCore.App` shared framework.

## Packages

| Package | Purpose | ASP.NET Core |
| --- | --- | --- |
| `McpHosting` | core: stdio, logging, configuration, identity, shutdown, observers | no |
| `McpHosting.Http` | Streamable HTTP, auth, `/mcp` guard, health, rate limiting, `MapHttpGet` | yes |
| `McpHosting.Prometheus` | optional adapter for tool call metrics | no |

A stdio-only server references `McpHosting`; an HTTP server references `McpHosting` + `McpHosting.Http`.

## Installation

From source:

```powershell
dotnet pack McpHosting.slnx -c Release -o .\artifacts\nuget
dotnet add package McpHosting --source .\artifacts\nuget --version 0.4.0
```

Or a direct project reference:

```xml
<ProjectReference Include="..\lib-mcp-transpor\src\McpHosting\McpHosting.csproj" />
<ProjectReference Include="..\lib-mcp-transpor\src\McpHosting.Http\McpHosting.Http.csproj" />
```

## Quick start

```csharp
using McpHosting;
using McpHosting.Configuration;
using McpHosting.Http;

var host = McpHost.Create(args, new McpHostingOptions
{
    ServerName  = "my-server",
    EnvPrefix   = "MY_SERVER",     // MY_SERVER_TRANSPORT / _PORT / _AUTH_TOKEN / _LOG
    Port        = 3927,            // valid range: 3000..65535
}, new HttpTransportFactory());    // without the factory the server supports stdio only

host.Services.AddSingleton<IMyService, MyService>();
host.WithToolsFromAssembly();      // tools from the entry assembly

return await host.RunAsync();      // the transport is selected from configuration
```

## Transports

- **stdio** (default): stdout is reserved for JSON-RPC; logs and diagnostics go to stderr only.
- **Streamable HTTP**: Kestrel, endpoint `/mcp` (configurable via `McpPath`), stateless by default.
- `ContentRootPath` is always `AppContext.BaseDirectory`: the server works when started from any working directory.

## Configuration

Source precedence (later overrides earlier):
`code defaults → JSON (--config / <PREFIX>_CONFIG) → env (<PREFIX>_…) → CLI`.

### CLI

| Flag | Purpose | Default |
| --- | --- | --- |
| `--transport stdio\|http` | transport (aliases: `streamable-http`, `http-stream`) | `stdio` |
| `--http`, `--stdio` | short form for selecting the transport | — |
| `--host <name>` | HTTP bind address | `127.0.0.1` |
| `--port <num>` | HTTP port (3000..65535) | `5000` |
| `--urls <url>` | full URL, overrides host/port | — |
| `--auth-token <token>` | require `Authorization: Bearer <token>` | disabled |
| `--allow-unauthenticated` | allow a non-loopback bind without a token (unsafe) | disabled |
| `--stateful` / `--stateless` | MCP sessions over HTTP | `stateless` |
| `--log <level>` | Debug/Information/Warning/Error/Critical/None (+ `warn`, `info`) | `Warning` |
| `--config <path>` | JSON configuration file | — |
| `-h, --help`, `-v, --version` | help/version | — |

Unknown flags are ignored; positional arguments are available in `CliParseResult.PositionalArgs`,
but the library does not interpret them.

### Environment variables

`<PREFIX>` is set by `McpHostingOptions.EnvPrefix` (default `MCP`).

| Variable | Configuration key |
| --- | --- |
| `<PREFIX>_TRANSPORT` | `McpHosting:Transport` |
| `<PREFIX>_HOST`, `<PREFIX>_PORT`, `<PREFIX>_URLS` | `Host`, `Port`, `Urls` |
| `<PREFIX>_AUTH_TOKEN` | `McpHosting:Auth:Token` |
| `<PREFIX>_ALLOW_UNAUTHENTICATED` | `McpHosting:Auth:AllowUnauthenticated` |
| `<PREFIX>_STATELESS` | `McpHosting:StatelessHttp` |
| `<PREFIX>_LOG` | `McpHosting:LogLevel` |
| `<PREFIX>_CONFIG` | path to the JSON file |
| `<PREFIX>_SHUTDOWN_TIMEOUT_SECONDS` | `McpHosting:ShutdownTimeoutSeconds` |
| `<PREFIX>_RATE_LIMIT_ENABLED/_PERMIT/_WINDOW_SECONDS` | `McpHosting:RateLimiting:*` |
| `<PREFIX>_HEALTH_READY_CACHE_SECONDS` | `McpHosting:Health:ReadyCacheSeconds` |

### JSON file

```json
{
  "McpHosting": {
    "Transport": "http",
    "Host": "127.0.0.1",
    "Port": 3927,
    "StatelessHttp": true,
    "LogLevel": "Warning",
    "ShutdownTimeoutSeconds": 10,
    "Auth": { "AcceptApiKeyHeader": true },
    "Guard": { "RequirePostOnly": true, "ValidateOriginOnLoopback": true },
    "RateLimiting": { "Enabled": false, "PermitLimit": 50, "WindowSeconds": 60, "QueueLimit": 0 },
    "Health": { "Enabled": true, "Path": "/health", "ReadyCacheSeconds": 15 }
  },
  "MyApp": { "Key": "value" }
}
```

Consumer sections are available through `host.Configuration` (`GetSection("MyApp")`).
An unknown key in the `McpHosting` section is a startup error. A token in the file is allowed, but
the library warns and recommends `<PREFIX>_AUTH_TOKEN`. Auto-discovery of `mcp.config.json` next to
the assembly is disabled by default (`AutoDiscoverConfigFile`).

## Default security policy

| Setting | Value |
| --- | --- |
| HTTP binding | `127.0.0.1` |
| non-loopback without a token | **startup refused** (exit code 4); bypass only with `--allow-unauthenticated` + warning |
| Token comparison | SHA-256 → `CryptographicOperations.FixedTimeEquals` (length-independent) |
| Headers | `Authorization: Bearer`, `X-Api-Key` (can be disabled) |
| Endpoint | `/mcp`, POST only, exact undecoded path (`/%6dcp` → 404, absolute-form target handled) |
| Origin | allow-list `localhost`/`127.0.0.1`/`::1` on loopback binds |
| Path exclusions | `/` is forbidden; an exclusion covering `/mcp` is a configuration error |
| Path overlaps | `McpPath` must not overlap health paths |
| Token over HTTP | warning about cleartext transmission (use TLS/tunnel) |
| Logs | stderr only, level `Warning` |
| Rate limiting | disabled by default |

## Health, rate limiting, metrics

- Health: `/health`, `/health/live`, `/health/ready` (+ readiness cache).
  For a custom check, implement `IReadinessCheck` and register it in DI.
- Rate limiting: fixed window, partition `token:<hash>` or `ip:<addr>`, response `429` + `Retry-After`;
  health paths are excluded, additional ones via `RateLimiting.ExcludedPaths`.
- Metrics: implement `IToolCallObserver` or use `PrometheusToolCallObserver`:

```csharp
if (host.IsHttpTransport)
{
    var observer = new PrometheusToolCallObserver("my_server");
    host.Services.AddSingleton<IToolCallObserver>(observer);

    host.MapHttpGet("/metrics", async context =>
    {
        context.Response.ContentType = "text/plain; version=0.0.4; charset=utf-8";
        await observer.Registry.CollectAndExportAsTextAsync(context.Response.Body, context.RequestAborted);
    });
}
```

Metrics: `<prefix>_tool_calls_total{tool,status}`, `<prefix>_tool_errors_total{tool}`,
`<prefix>_tool_call_duration_seconds{tool}`. The observer is wired through an SDK request filter,
so no manual instrumentation is needed in each tool. `MapHttpGet` is available in HTTP mode only.

### Customizing McpServerOptions

The library sets `ServerInfo` and `ServerInstructions`. Everything else (`Capabilities`, `ProtocolVersion`,
`InitializationTimeout`, `ScopeRequests`, …) can be extended or overridden — consumer configuration
is applied after the library configuration:

```csharp
host.ConfigureMcpServer(options =>
{
    options.Capabilities ??= new ServerCapabilities();
    options.Capabilities.Experimental = new Dictionary<string, object>
    {
        // the SDK serializes object values only as JsonElement.
        ["my-feature"] = JsonSerializer.SerializeToElement(new { enabled = true }),
    };
});
```

Call it before `RunAsync()`. `Experimental`/`Extensions` values must be `JsonElement`:
a nested `Dictionary<string, object>` makes the `initialize` response fail with an internal SDK error.

## Build and tests

```powershell
dotnet build McpHosting.slnx -c Release
dotnet test  McpHosting.slnx -c Release
dotnet pack  McpHosting.slnx -c Release -o .\artifacts\nuget
```

Package versions live only in `Directory.Packages.props` (Central Package Management); the SDK is pinned
in `global.json`; XML documentation for the public API is mandatory (`CS1591` = warning under
`TreatWarningsAsErrors`).

## Repository layout

```text
src/McpHosting             core: stdio, configuration, logging, observers
src/McpHosting.Http        Streamable HTTP, auth, guard, health, rate limiting
src/McpHosting.Prometheus  optional metrics adapter
samples/EchoServer         minimal server: both transports, /metrics
tests/McpHosting.Tests     unit and integration tests
```

License: MIT.
