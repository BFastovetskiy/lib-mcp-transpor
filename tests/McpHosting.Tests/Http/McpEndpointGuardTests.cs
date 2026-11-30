using McpHosting.Http.Guard;

namespace McpHosting.Tests.Http;

public class McpEndpointGuardTests
{
    [Theory]
    [InlineData("/mcp", true)]
    [InlineData("/mcp?session=1", true)]
    [InlineData("http://example.com/mcp", true)]
    [InlineData("https://example.com/mcp?session=1", true)]
    [InlineData("/mcp/", false)]
    [InlineData("/%6dcp", false)]
    [InlineData("http://example.com/%6dcp", false)]
    [InlineData("/mcp/extra", false)]
    [InlineData("/MCP", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void MatchesRawTarget_ComparesUndecodedPathExactly(string? rawTarget, bool expected)
    {
        Assert.Equal(expected, McpEndpointGuardMiddleware.MatchesRawTarget(rawTarget, "/mcp"));
    }
}
