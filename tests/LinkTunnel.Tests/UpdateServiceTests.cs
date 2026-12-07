namespace LinkTunnel.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("v1.4.4", 1, 4, 4)]
    [InlineData("1.5.0", 1, 5, 0)]
    public void ParsesReleaseTags(string text, int major, int minor, int build)
    {
        Assert.True(UpdateService.TryParseTag(text, out var version));
        Assert.Equal(new Version(major, minor, build), version);
    }

    [Theory]
    [InlineData("latest")]
    [InlineData("v1")]
    [InlineData("v1.2.3.4")]
    public void RejectsInvalidReleaseTags(string text) =>
        Assert.False(UpdateService.TryParseTag(text, out _));

    [Fact]
    public void ParsesChecksumForExactArchive()
    {
        const string text =
            "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF  Hummingbird-v1.4.4-Windows-x64-Bundled.zip\r\n";

        Assert.True(UpdateService.TryParseChecksum(
            text, "Hummingbird-v1.4.4-Windows-x64-Bundled.zip", out var checksum));
        Assert.Equal(64, checksum.Length);
    }

    [Fact]
    public void RejectsChecksumForDifferentArchive()
    {
        const string text =
            "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF  other.zip";

        Assert.False(UpdateService.TryParseChecksum(
            text, "Hummingbird-v1.4.4-Windows-x64-Bundled.zip", out _));
    }
}
