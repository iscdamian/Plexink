using System.Security.Cryptography;
using System.Text;
using PlexInk.Core.Common;

namespace PlexInk.Core.Security;

/// <summary>
/// Keyed from AUTH_TOKEN_SIGNING_KEY: HMAC-SHA256 hashing of bearer secrets (sessions, sign-in links/codes, client links)
/// and AES-GCM encryption of stored secrets (private iCal feed URLs). Raw tokens are never stored.
/// </summary>
public sealed class TokenProtector
{
    private readonly byte[] _hashKey;
    private readonly byte[] _encryptionKey;

    public TokenProtector(AuthSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TokenSigningKey) || settings.TokenSigningKey.Length < 32)
        {
            throw new InvalidOperationException("AUTH_TOKEN_SIGNING_KEY must be at least 32 characters.");
        }

        var ikm = Encoding.UTF8.GetBytes(settings.TokenSigningKey);
        _hashKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 32, info: Encoding.UTF8.GetBytes("plexink:token-hash:v1"));
        _encryptionKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 32, info: Encoding.UTF8.GetBytes("plexink:secret-encryption:v1"));
    }

    /// <summary>URL-safe random token with 256 bits of entropy.</summary>
    public static string CreateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string CreateNumericCode(int digits = 6)
    {
        var max = (int)Math.Pow(10, digits);
        return RandomNumberGenerator.GetInt32(0, max).ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
    }

    public string Hash(string purpose, string value) =>
        Convert.ToHexString(HMACSHA256.HashData(_hashKey, Encoding.UTF8.GetBytes(purpose + ":" + value))).ToLowerInvariant();

    public static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    public string EncryptString(string plaintext)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_encryptionKey, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return "v1." + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string DecryptString(string protectedValue)
    {
        if (!protectedValue.StartsWith("v1.", StringComparison.Ordinal))
        {
            throw new CryptographicException("Unknown protected value format.");
        }

        var data = Convert.FromBase64String(protectedValue[3..]);
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(_encryptionKey, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
        return Encoding.UTF8.GetString(plain);
    }
}

public static class HashPurposes
{
    public const string Session = "session";
    public const string LoginToken = "login-token";
    public const string LoginCode = "login-code";
    public const string ClientLink = "client-link";
}
