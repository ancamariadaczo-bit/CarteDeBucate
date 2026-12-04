using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;

internal static class AccountTokenCodec
{
    private const int TokenSize = 32;
    private const int EncodedTokenLength = 43;

    internal static (string RawToken, byte[] TokenHash) CreateToken()
    {
        byte[] rawTokenBytes = RandomNumberGenerator.GetBytes(TokenSize);

        try
        {
            return (
                WebEncoders.Base64UrlEncode(rawTokenBytes),
                SHA256.HashData(rawTokenBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawTokenBytes);
        }
    }

    internal static bool TryHashToken(string? token, out byte[] tokenHash)
    {
        tokenHash = [];

        if (token is null || token.Length != EncodedTokenLength || !IsBase64Url(token))
        {
            return false;
        }

        byte[] rawToken;

        try
        {
            rawToken = WebEncoders.Base64UrlDecode(token);
        }
        catch (FormatException)
        {
            return false;
        }

        try
        {
            if (rawToken.Length != TokenSize)
            {
                return false;
            }

            tokenHash = SHA256.HashData(rawToken);
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawToken);
        }
    }

    private static bool IsBase64Url(string token)
    {
        foreach (char character in token)
        {
            if (!(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
