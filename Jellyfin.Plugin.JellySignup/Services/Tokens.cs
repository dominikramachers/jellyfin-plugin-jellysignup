using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.JellySignup.Services;

public static class Tokens
{
    // Ohne leicht verwechselbare Zeichen (0/O, 1/I/L).
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string NewCode()
    {
        var s = RandomNumberGenerator.GetString(CodeAlphabet, 12);
        return s[..4] + "-" + s[4..8] + "-" + s[8..];
    }

    public static string NormalizeCode(string code) =>
        code.Replace("-", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();

    public static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
