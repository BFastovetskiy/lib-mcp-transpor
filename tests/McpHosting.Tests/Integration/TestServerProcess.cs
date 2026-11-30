using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace McpHosting.Tests.Integration;

/// <summary>Launches the built sample server as a separate process and waits for the HTTP port to become ready.</summary>
internal sealed class TestServerProcess : IAsyncDisposable
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);

    private readonly Process _process;

    private TestServerProcess(Process process, int port)
    {
        _process = process;
        Port = port;
    }

    public int Port { get; }

    public HttpClient CreateClient() => new()
    {
        BaseAddress = new Uri($"http://127.0.0.1:{Port}"),
        Timeout = TimeSpan.FromSeconds(20),
    };

    public static async Task<TestServerProcess> StartAsync(
        string[]? extraArguments = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var port = GetFreePort();
        var arguments = new List<string> { "--transport", "http", "--port", port.ToString() };
        if (extraArguments is not null)
            arguments.AddRange(extraArguments);

        var startInfo = CreateStartInfo([.. arguments]);
        if (environment is not null)
        {
            foreach (var (key, value) in environment)
                startInfo.Environment[key] = value;
        }

        var process = Process.Start(startInfo)!;
        _ = process.StandardOutput.ReadToEndAsync(); // drain stdout so the pipe does not block the process

        var stderr = new StringBuilder();
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is null)
                return;

            lock (stderr)
                stderr.AppendLine(args.Data);

            if (args.Data.Contains("HTTP transport listening on", StringComparison.Ordinal))
                ready.TrySetResult(true);
        };
        process.BeginErrorReadLine();

        var exitTask = process.WaitForExitAsync();

        try
        {
            var completed = await Task.WhenAny(ready.Task, exitTask).WaitAsync(StartupTimeout);
            if (completed == exitTask)
            {
                string diagnostics;
                lock (stderr)
                    diagnostics = stderr.ToString();

                throw new InvalidOperationException(
                    $"HTTP server exited during startup (exit code {process.ExitCode}). stderr:\n{diagnostics}");
            }
        }
        catch (TimeoutException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);

            string diagnostics;
            lock (stderr)
                diagnostics = stderr.ToString();

            throw new InvalidOperationException($"HTTP server did not start in time. stderr:\n{diagnostics}");
        }
        catch (Exception)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);

            process.Dispose();
            throw;
        }

        return new TestServerProcess(process, port);
    }

    public static ProcessStartInfo CreateStartInfo(params string[] arguments)
    {
        var dll = EchoServerPath();
        Assert.True(File.Exists(dll), $"EchoServer is not built: {dll}");

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(dll)!,
        };

        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(dll);
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        startInfo.Environment.Remove("MCP_TRANSPORT");
        startInfo.Environment.Remove("MCP_PORT");
        startInfo.Environment.Remove("MCP_AUTH_TOKEN");
        startInfo.Environment.Remove("ECHO_TRANSPORT");
        startInfo.Environment.Remove("ECHO_PORT");
        startInfo.Environment.Remove("ECHO_AUTH_TOKEN");
        startInfo.Environment.Remove("ECHO_RATE_LIMIT_ENABLED");
        startInfo.Environment.Remove("ECHO_RATE_LIMIT_PERMIT");
        startInfo.Environment.Remove("ECHO_RATE_LIMIT_WINDOW_SECONDS");
        startInfo.Environment.Remove("ECHO_DEMO_EXPERIMENTAL");
        startInfo.Environment["ECHO_LOG"] = "Information";

        return startInfo;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        catch (InvalidOperationException)
        {
            // The process has already exited.
        }
        finally
        {
            _process.Dispose();
        }
    }

    internal static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string EchoServerPath()
    {
        var configuration = ResolveConfigurationName();
        var root = FindRepoRoot();
        return Path.Combine(root, "samples", "EchoServer", "bin", configuration, "net10.0", "EchoServer.dll");
    }

    private static string ResolveConfigurationName()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && directory.Name is not ("Debug" or "Release"))
            directory = directory.Parent;

        return directory?.Name ?? "Debug";
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "McpHosting.slnx")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root (McpHosting.slnx) not found above the test output directory.");
    }
}
