# McpHosting

**English version:** [README.en.md](README.en.md)

Библиотека хостинга MCP-серверов для .NET 10: единый способ поднять stdio или Streamable HTTP,
не дублируя в каждом сервере транспортную обвязку, конфигурацию и защиту HTTP-поверхности.

## Возможности

- **Два транспорта** — stdio (по умолчанию) и Streamable HTTP, выбор через CLI/env/JSON.
- **Инвариант stdout** — в stdio-режиме stdout принадлежит JSON-RPC, все логи принудительно идут в stderr.
- **Конфигурация с предсказуемым приоритетом** — CLI → env → JSON → дефолты кода.
- **HTTP-безопасность по умолчанию** — loopback-бинд, обязательный токен для внешнего интерфейса,
  timing-safe сравнение, guard эндпоинта, Origin allow-list.
- **Эксплуатация** — health/live/ready, rate limiting, корректное завершение, наблюдатели вызовов инструментов.
- **Кастомизация** — доступ к `McpServerOptions` после конфигурации библиотеки.

## Требования

- .NET 10 SDK (сборка) / .NET 10 runtime (запуск).
- Для HTTP-транспорта используется shared framework `Microsoft.AspNetCore.App`.

## Пакеты

| Пакет | Назначение | ASP.NET Core |
| --- | --- | --- |
| `McpHosting` | ядро: stdio, логирование, конфигурация, идентичность, shutdown, наблюдатели | нет |
| `McpHosting.Http` | Streamable HTTP, auth, guard `/mcp`, health, rate limiting, `MapHttpGet` | да |
| `McpHosting.Prometheus` | опциональный адаптер метрик вызовов инструментов | нет |

Сервер только со stdio ссылает `McpHosting`; сервер с HTTP — `McpHosting` + `McpHosting.Http`.

## Установка

Из исходников:

```powershell
dotnet pack McpHosting.slnx -c Release -o .\artifacts\nuget
dotnet add package McpHosting --source .\artifacts\nuget --version 0.4.0
```

Или прямая ссылка на проект:

```xml
<ProjectReference Include="..\lib-mcp-transpor\src\McpHosting\McpHosting.csproj" />
<ProjectReference Include="..\lib-mcp-transpor\src\McpHosting.Http\McpHosting.Http.csproj" />
```

## Быстрый старт

```csharp
using McpHosting;
using McpHosting.Configuration;
using McpHosting.Http;

var host = McpHost.Create(args, new McpHostingOptions
{
    ServerName  = "my-server",
    EnvPrefix   = "MY_SERVER",     // MY_SERVER_TRANSPORT / _PORT / _AUTH_TOKEN / _LOG
    Port        = 3927,            // допустимый диапазон: 3000..65535
}, new HttpTransportFactory());    // без фабрики сервер поддерживает только stdio

host.Services.AddSingleton<IMyService, MyService>();
host.WithToolsFromAssembly();      // инструменты входной сборки

return await host.RunAsync();      // транспорт выбирается по настройкам
```

## Транспорты

- **stdio** (по умолчанию): stdout занят JSON-RPC, логи и диагностика — только в stderr.
- **Streamable HTTP**: Kestrel, эндпоинт `/mcp` (настраивается `McpPath`), по умолчанию stateless.
- `ContentRootPath` всегда `AppContext.BaseDirectory`: сервер работает при запуске из любого рабочего каталога.

## Конфигурация

Приоритет источников (позднее перебивает ранее):
`дефолты кода → JSON (--config / <PREFIX>_CONFIG) → env (<PREFIX>_…) → CLI`.

### CLI

| Флаг | Назначение | По умолчанию |
| --- | --- | --- |
| `--transport stdio\|http` | транспорт (алиасы: `streamable-http`, `http-stream`) | `stdio` |
| `--http`, `--stdio` | короткая форма выбора транспорта | — |
| `--host <name>` | адрес привязки HTTP | `127.0.0.1` |
| `--port <num>` | порт HTTP (3000..65535) | `5000` |
| `--urls <url>` | полный URL, переопределяет host/port | — |
| `--auth-token <token>` | требовать `Authorization: Bearer <token>` | выключено |
| `--allow-unauthenticated` | разрешить non-loopback бинд без токена (небезопасно) | выключено |
| `--stateful` / `--stateless` | MCP-сессии в HTTP | `stateless` |
| `--log <level>` | Debug/Information/Warning/Error/Critical/None (+ `warn`, `info`) | `Warning` |
| `--config <path>` | JSON-файл конфигурации | — |
| `-h, --help`, `-v, --version` | справка/версия | — |

Неизвестные флаги игнорируются; позиционные аргументы доступны в `CliParseResult.PositionalArgs`,
но библиотека их не интерпретирует.

### Переменные окружения

`<PREFIX>` задаётся в `McpHostingOptions.EnvPrefix` (по умолчанию `MCP`).

| Переменная | Ключ конфигурации |
| --- | --- |
| `<PREFIX>_TRANSPORT` | `McpHosting:Transport` |
| `<PREFIX>_HOST`, `<PREFIX>_PORT`, `<PREFIX>_URLS` | `Host`, `Port`, `Urls` |
| `<PREFIX>_AUTH_TOKEN` | `McpHosting:Auth:Token` |
| `<PREFIX>_ALLOW_UNAUTHENTICATED` | `McpHosting:Auth:AllowUnauthenticated` |
| `<PREFIX>_STATELESS` | `McpHosting:StatelessHttp` |
| `<PREFIX>_LOG` | `McpHosting:LogLevel` |
| `<PREFIX>_CONFIG` | путь к JSON-файлу |
| `<PREFIX>_SHUTDOWN_TIMEOUT_SECONDS` | `McpHosting:ShutdownTimeoutSeconds` |
| `<PREFIX>_RATE_LIMIT_ENABLED/_PERMIT/_WINDOW_SECONDS` | `McpHosting:RateLimiting:*` |
| `<PREFIX>_HEALTH_READY_CACHE_SECONDS` | `McpHosting:Health:ReadyCacheSeconds` |

### JSON-файл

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

Секции потребителя доступны через `host.Configuration` (`GetSection("MyApp")`).
Неизвестный ключ в секции `McpHosting` — ошибка старта. Токен в файле допустим, но библиотека
предупреждает и рекомендует `<PREFIX>_AUTH_TOKEN`. Автопоиск `mcp.config.json` рядом со сборкой
выключен по умолчанию (`AutoDiscoverConfigFile`).

## Политика безопасности по умолчанию

| Параметр | Значение |
| --- | --- |
| HTTP-биндинг | `127.0.0.1` |
| non-loopback без токена | **отказ старта** (код 4); обход — только `--allow-unauthenticated` + warning |
| Сравнение токена | SHA-256 → `CryptographicOperations.FixedTimeEquals` (независимо от длины) |
| Заголовки | `Authorization: Bearer`, `X-Api-Key` (отключается) |
| Эндпоинт | `/mcp`, только POST, точный недекодированный путь (`/%6dcp` → 404, absolute-form target обрабатывается) |
| Origin | allow-list `localhost`/`127.0.0.1`/`::1` при loopback-бине |
| Исключения путей | `/` запрещён; исключение, покрывающее `/mcp`, — ошибка конфигурации |
| Пересечения путей | `McpPath` не может пересекаться с health-путями |
| Токен по HTTP | предупреждение о передаче по открытому каналу (нужен TLS/туннель) |
| Логи | только stderr, уровень `Warning` |
| Rate limiting | выключен по умолчанию |

## Health, rate limiting, метрики

- Health: `/health`, `/health/live`, `/health/ready` (+ кэш readiness).
  Своя проверка — реализовать `IReadinessCheck` и зарегистрировать в DI.
- Rate limiting: fixed window, partition `token:<hash>` или `ip:<addr>`, ответ `429` + `Retry-After`;
  health-пути исключены, дополнительные — через `RateLimiting.ExcludedPaths`.
- Метрики: реализовать `IToolCallObserver` либо взять `PrometheusToolCallObserver`:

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

Метрики: `<prefix>_tool_calls_total{tool,status}`, `<prefix>_tool_errors_total{tool}`,
`<prefix>_tool_call_duration_seconds{tool}`. Наблюдатель подключается request-фильтром SDK,
поэтому ручная обвязка в каждом инструменте не нужна. `MapHttpGet` доступен только в HTTP-режиме.

### Кастомизация McpServerOptions

Библиотека задаёт `ServerInfo` и `ServerInstructions`. Остальное (`Capabilities`, `ProtocolVersion`,
`InitializationTimeout`, `ScopeRequests`, …) можно дополнить или переопределить — конфигурация
потребителя применяется после библиотечной:

```csharp
host.ConfigureMcpServer(options =>
{
    options.Capabilities ??= new ServerCapabilities();
    options.Capabilities.Experimental = new Dictionary<string, object>
    {
        // object-значения SDK сериализует только как JsonElement.
        ["my-feature"] = JsonSerializer.SerializeToElement(new { enabled = true }),
    };
});
```

Вызывать до `RunAsync()`. Значения `Experimental`/`Extensions` обязаны быть `JsonElement`:
вложенный `Dictionary<string, object>` роняет `initialize`-ответ внутренней ошибкой SDK.

## Сборка и тесты

```powershell
dotnet build McpHosting.slnx -c Release
dotnet test  McpHosting.slnx -c Release
dotnet pack  McpHosting.slnx -c Release -o .\artifacts\nuget
```

Версии пакетов — только в `Directory.Packages.props` (Central Package Management); SDK зафиксирован
в `global.json`; XML-документация публичного API обязательна (`CS1591` = warning при
`TreatWarningsAsErrors`).

## Состав

```text
src/McpHosting             ядро: stdio, конфигурация, логирование, наблюдатели
src/McpHosting.Http        Streamable HTTP, auth, guard, health, rate limiting
src/McpHosting.Prometheus  опциональный адаптер метрик
samples/EchoServer         минимальный сервер: оба транспорта, /metrics
tests/McpHosting.Tests     юнит- и интеграционные тесты
```

Лицензия: MIT.
