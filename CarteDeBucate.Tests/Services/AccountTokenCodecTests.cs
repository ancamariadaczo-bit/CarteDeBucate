using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;

public sealed class AccountTokenCodecTests
{
    [Fact]
    public void CreateToken_ShouldGenerateAUrlSafe256BitTokenAndMatchingHash()
    {
        (string rawToken, byte[] tokenHash) = AccountTokenCodec.CreateToken();

        Assert.Matches("^[A-Za-z0-9_-]{43}$", rawToken);

        byte[] rawTokenBytes = WebEncoders.Base64UrlDecode(rawToken);
        Assert.Equal(32, rawTokenBytes.Length);
        Assert.Equal(SHA256.HashData(rawTokenBytes), tokenHash);
    }

    [Fact]
    public void TryHashToken_WithValidUrlSafeToken_ShouldReturnMatchingHash()
    {
        byte[] rawTokenBytes = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();
        string rawToken = WebEncoders.Base64UrlEncode(rawTokenBytes);

        bool result = AccountTokenCodec.TryHashToken(rawToken, out byte[] tokenHash);

        Assert.True(result);
        Assert.Equal(SHA256.HashData(rawTokenBytes), tokenHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("+++++++++++++++++++++++++++++++++++++++++++")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void TryHashToken_WithMalformedOrWrongLengthToken_ShouldRejectIt(string? token)
    {
        bool result = AccountTokenCodec.TryHashToken(token, out byte[] tokenHash);

        Assert.False(result);
        Assert.Empty(tokenHash);
    }
}
