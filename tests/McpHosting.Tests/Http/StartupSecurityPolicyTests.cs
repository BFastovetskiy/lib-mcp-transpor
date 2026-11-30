using McpHosting.Configuration;
using McpHosting.Http.Security;

namespace McpHosting.Tests.Http;

public class StartupSecurityPolicyTests
{
    private static McpHostingOptions Options() => new()
    {
        ServerName = "test-server",
        Transport = TransportKind.Http,
    };

    [Fact]
    public void LoopbackWithoutToken_IsAllowed()
    {
        var options = Options();

        Assert.Empty(StartupSecurityPolicy.Validate(options));
        Assert.Empty(StartupSecurityPolicy.Warnings(options));
    }

    [Fact]
    public void NonLoopbackWithoutToken_IsRejected()
    {
        var options = Options();
        options.Host = "0.0.0.0";

        var errors = StartupSecurityPolicy.Validate(options);

        Assert.NotEmpty(errors);
        Assert.Contains(errors, error => error.Contains("Refusing", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("--auth-token", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("--allow-unauthenticated", StringComparison.Ordinal));
    }

    [Fact]
    public void NonLoopbackWithExplicitOptOut_IsAllowedWithWarning()
    {
        var options = Options();
        options.Host = "0.0.0.0";
        options.Auth.AllowUnauthenticated = true;

        Assert.Empty(StartupSecurityPolicy.Validate(options));

        var warnings = StartupSecurityPolicy.Warnings(options);
        Assert.Contains(warnings, warning => warning.Contains("WITHOUT authentication", StringComparison.Ordinal));
    }

    [Fact]
    public void NonLoopbackWithToken_IsAllowedWithWarning()
    {
        var options = Options();
        options.Host = "0.0.0.0";
        options.Auth.Token = "secret";

        Assert.Empty(StartupSecurityPolicy.Validate(options));

        var warnings = StartupSecurityPolicy.Warnings(options);
        Assert.Contains(warnings, warning => warning.Contains("bearer-token authentication is enabled", StringComparison.Ordinal));
    }

    [Fact]
    public void NonLoopbackWithTokenOverPlainHttp_WarnsAboutTls()
    {
        var options = Options();
        options.Host = "0.0.0.0";
        options.Auth.Token = "secret";

        var warnings = StartupSecurityPolicy.Warnings(options);

        Assert.Contains(warnings, warning => warning.Contains("plain HTTP", StringComparison.Ordinal));
    }

    [Fact]
    public void NonLoopbackWithTokenOverHttps_DoesNotWarnAboutTls()
    {
        var options = Options();
        options.Urls = "https://example.com:8443";
        options.Auth.Token = "secret";

        var warnings = StartupSecurityPolicy.Warnings(options);

        Assert.DoesNotContain(warnings, warning => warning.Contains("plain HTTP", StringComparison.Ordinal));
    }

    [Fact]
    public void UrlsOverrideHostAndPort_InPolicyCheck()
    {
        var options = Options();
        options.Host = "0.0.0.0";
        options.Urls = "http://127.0.0.1:5000";

        Assert.Empty(StartupSecurityPolicy.Validate(options));
    }

    [Fact]
    public void DisabledRejection_AllowsNonLoopbackWithoutWarning()
    {
        var options = Options();
        options.Host = "0.0.0.0";
        options.Auth.RejectNonLoopbackWithoutToken = false;

        Assert.Empty(StartupSecurityPolicy.Validate(options));
        Assert.Empty(StartupSecurityPolicy.Warnings(options));
    }
}
