using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace McpHosting.Tests.Integration;

/// <summary>
/// The library's main invariant: in stdio mode, stdout contains only JSON-RPC frames,
/// and all logs go to stderr. The test launches the built sample as a separate process.
/// </summary>
public class StdoutPurityTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private const string InitializeRequest =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"stdout-purity-test","version":"1.0.0"}}}""";

    private const string InitializedNotification =
        """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

    private const string ToolsListRequest =
        """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""";

    [Fact]
    public async Task StdioServer_WritesOnlyJsonRpcToStdout()
    {
        using var process = StartServer();

        try
        {
            var stderrTask = process.StandardError.ReadToEndAsync();

            await SendAsync(process, InitializeRequest);
            var initializeResponse = await ReadResponseAsync(process.StandardOutput, expectedId: 1);

            using (var document = JsonDocument.Parse(initializeResponse))
            {
                var result = document.RootElement.GetProperty("result");
                var serverInfo = result.GetProperty("serverInfo");
                Assert.Equal("echo-server", serverInfo.GetProperty("name").GetString());
                Assert.False(string.IsNullOrWhiteSpace(serverInfo.GetProperty("version").GetString()));
                Assert.False(string.IsNullOrWhiteSpace(result.GetProperty("protocolVersion").GetString()));
            }

            await SendAsync(process, InitializedNotification);
            await SendAsync(process, ToolsListRequest);
            var toolsResponse = await ReadResponseAsync(process.StandardOutput, expectedId: 2);

            using (var document = JsonDocument.Parse(toolsResponse))
            {
                Assert.True(
                    document.RootElement.TryGetProperty("result", out var result),
                    $"tools/list failed: {toolsResponse}");

                var tools = result.GetProperty("tools");
                Assert.True(tools.GetArrayLength() > 0, "tools/list must return at least one tool");
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync().WaitAsync(Timeout);

            // Everything left in stdout after stdin is closed must also be JSON-RPC.
            while (await ReadLineOrNullAsync(process.StandardOutput) is { } line)
            {
                if (line.Length == 0)
                    continue;

                AssertJsonRpcLine(line);
            }

            var stderr = await stderrTask.WaitAsync(Timeout);
            Assert.Equal(0, process.ExitCode);

            // Diagnostics at Debug logging must go to stderr, not stdout.
            Assert.False(string.IsNullOrWhiteSpace(stderr), "expected diagnostic output on stderr at ECHO_LOG=Debug");
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task Help_PrintsUsageToStdout_AndExitsZero()
    {
        var startInfo = CreateStartInfo("--help");
        using var process = Process.Start(startInfo)!;

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync().WaitAsync(Timeout);

            var stdout = await stdoutTask.WaitAsync(Timeout);
            var stderr = await stderrTask.WaitAsync(Timeout);

            Assert.Equal(0, process.ExitCode);
            Assert.Contains("Usage:", stdout, StringComparison.Ordinal);
            Assert.Contains("--transport", stdout, StringComparison.Ordinal);
            Assert.Contains("ECHO_AUTH_TOKEN", stdout, StringComparison.Ordinal);
            Assert.Equal(string.Empty, stderr);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private static Process StartServer() => Process.Start(CreateStartInfo())!;

    private static ProcessStartInfo CreateStartInfo(params string[] arguments)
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

        // Isolation from the machine environment: the test must not depend on anyone's MCP_*/ECHO_* variables.
        startInfo.Environment.Remove("MCP_TRANSPORT");
        startInfo.Environment.Remove("MCP_PORT");
        startInfo.Environment.Remove("ECHO_TRANSPORT");
        startInfo.Environment.Remove("ECHO_PORT");
        startInfo.Environment["ECHO_LOG"] = "Debug";

        return startInfo;
    }

    private static async Task SendAsync(Process process, string json)
    {
        await process.StandardInput.WriteLineAsync(json);
        await process.StandardInput.FlushAsync();
    }

    private static async Task<string> ReadResponseAsync(StreamReader stdout, int expectedId)
    {
        while (true)
        {
            var line = await ReadLineOrNullAsync(stdout);
            Assert.NotNull(line);

            if (line.Length == 0)
                continue;

            using var document = ParseJsonRpcLine(line);

            if (document.RootElement.TryGetProperty("id", out var id) &&
                id.ValueKind == JsonValueKind.Number &&
                id.GetInt32() == expectedId)
            {
                return line;
            }
        }
    }

    private static async Task<string?> ReadLineOrNullAsync(StreamReader reader) =>
        await reader.ReadLineAsync().WaitAsync(Timeout);

    private static void AssertJsonRpcLine(string line) => ParseJsonRpcLine(line).Dispose();

    private static JsonDocument ParseJsonRpcLine(string line)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException exception)
        {
            Assert.Fail($"Non-JSON data on stdout: '{line}'. {exception.Message}");
            throw; // unreachable, Assert.Fail throws
        }

        Assert.True(
            document.RootElement.TryGetProperty("jsonrpc", out var version) &&
            version.GetString() == "2.0",
            $"stdout line is not JSON-RPC 2.0: '{line}'");

        return document;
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
