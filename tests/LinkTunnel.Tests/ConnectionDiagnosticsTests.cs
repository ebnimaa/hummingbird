namespace LinkTunnel.Tests;

public sealed class ConnectionDiagnosticsTests
{
    [Theory]
    [InlineData("WARP timed out. Make sure your proxy server relays UDP.", "Reconnect WARP")]
    [InlineData("REALITY verification failed", "current share link")]
    [InlineData("configure tun interface failed", "Restart Windows")]
    public void ClassifyReturnsAnActionableRecommendation(string error, string expected)
    {
        var recommendation = ConnectionDiagnostics.Classify(error, null);

        Assert.Contains(expected, recommendation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SupportReportRedactsNoConfiguredSecretsBecauseOnlyEngineTextIsCopied()
    {
        var diagnostic = ConnectionDiagnostics.Create(
            "Could not connect",
            "WARP timed out",
            "[sing-box] handshake failed");

        Assert.Contains("Hummingbird", diagnostic.Report);
        Assert.Contains("WARP timed out", diagnostic.Report);
        Assert.Contains("handshake failed", diagnostic.Report);
        Assert.DoesNotContain("PrivateKey", diagnostic.Report);
    }
}
