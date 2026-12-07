using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class McpSecretProtector(IOptions<ShiprocketMcpOptions> options, IHostEnvironment environment)
{
    private readonly byte[] _key = LoadKey(options.Value, environment);

    public string Protect(string value)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[Encoding.UTF8.GetByteCount(value)];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, tag.Length);
        aes.Encrypt(nonce, Encoding.UTF8.GetBytes(value), cipher, tag);
        return $"v1.{Convert.ToBase64String(nonce)}.{Convert.ToBase64String(cipher)}.{Convert.ToBase64String(tag)}";
    }

    public string Unprotect(string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 4 || parts[0] != "v1") throw new CryptographicException("Invalid encrypted Shiprocket token.");
        var nonce = Convert.FromBase64String(parts[1]);
        var cipher = Convert.FromBase64String(parts[2]);
        var tag = Convert.FromBase64String(parts[3]);
        var clear = new byte[cipher.Length];
        using var aes = new AesGcm(_key, tag.Length);
        aes.Decrypt(nonce, cipher, tag, clear);
        return Encoding.UTF8.GetString(clear);
    }

    private static byte[] LoadKey(ShiprocketMcpOptions options, IHostEnvironment environment)
    {
        var encoded = string.IsNullOrWhiteSpace(options.TokenEncryptionKey)
            ? Environment.GetEnvironmentVariable("TOKEN_ENC_KEY")
            : options.TokenEncryptionKey;
        if (string.IsNullOrWhiteSpace(encoded))
        {
            if (environment.IsProduction()) throw new InvalidOperationException("ShiprocketMcp:TokenEncryptionKey (TOKEN_ENC_KEY) is required in production.");
            return RandomNumberGenerator.GetBytes(32);
        }
        byte[] key;
        try { key = Convert.FromBase64String(encoded); }
        catch (FormatException exception) { throw new InvalidOperationException("TOKEN_ENC_KEY must be base64 encoded.", exception); }
        if (key.Length != 32) throw new InvalidOperationException("TOKEN_ENC_KEY must decode to exactly 32 bytes.");
        return key;
    }
}
