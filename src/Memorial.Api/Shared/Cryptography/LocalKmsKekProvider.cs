using System.Security.Cryptography;

namespace Memorial.Api.Shared.Cryptography;

public sealed class LocalKmsKekProvider(
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<LocalKmsKekProvider> logger) : IKekProvider
{
    private readonly Lock _sync = new();
    private byte[]? _key;

    public string KeyId => configuration["Crypto:LocalKeyId"] ?? "local-v1";

    public byte[] WrapDek(byte[] dek)
    {
        if (dek.Length != 32)
        {
            throw new ArgumentException("A DEK must contain exactly 32 bytes.", nameof(dek));
        }

        var key = GetKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var ciphertext = new byte[dek.Length];
        var aad = System.Text.Encoding.UTF8.GetBytes($"dek-wrap|{KeyId}|v1");
        try
        {
            using (var aes = new AesGcm(key, 16))
            {
                aes.Encrypt(nonce, dek, ciphertext, tag, aad);
            }

            var result = new byte[nonce.Length + tag.Length + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, result, nonce.Length, tag.Length);
            Buffer.BlockCopy(ciphertext, 0, result, nonce.Length + tag.Length, ciphertext.Length);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(aad);
        }
    }

    public byte[] UnwrapDek(byte[] wrappedDek)
    {
        if (wrappedDek.Length != 60)
        {
            throw new CryptographicException("Invalid wrapped DEK length.");
        }

        var key = GetKey();
        var nonce = wrappedDek[..12];
        var tag = wrappedDek[12..28];
        var ciphertext = wrappedDek[28..];
        var dek = new byte[32];
        var aad = System.Text.Encoding.UTF8.GetBytes($"dek-wrap|{KeyId}|v1");
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ciphertext, tag, dek, aad);
            return dek;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(aad);
        }
    }

    private byte[] GetKey()
    {
        lock (_sync)
        {
            if (_key is not null)
            {
                return (byte[])_key.Clone();
            }

            var configured = configuration["Crypto:LocalKekBase64"];
            if (string.IsNullOrWhiteSpace(configured))
            {
                if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
                {
                    throw new InvalidOperationException("Crypto:LocalKekBase64 must contain a 32-byte KEK in Production.");
                }

                _key = RandomNumberGenerator.GetBytes(32);
                logger.LogWarning("Using a temporary in-memory KEK for local development; never use it in Production.");
                return (byte[])_key.Clone();
            }

            byte[] key;
            try
            {
                key = Convert.FromBase64String(configured);
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException("Crypto:LocalKekBase64 must be valid Base64.", exception);
            }

            if (key.Length != 32)
            {
                CryptographicOperations.ZeroMemory(key);
                throw new InvalidOperationException("Crypto:LocalKekBase64 must decode to exactly 32 bytes.");
            }

            _key = key;
            return (byte[])_key.Clone();
        }
    }
}
