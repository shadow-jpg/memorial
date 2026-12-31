using System.Security.Cryptography;
using System.Text;

namespace Memorial.Api.Shared.Cryptography;

public sealed class AesGcmFieldEncryptionService(IKekProvider kekProvider) : IFieldEncryptionService
{
    private const string FormatVersion = "v1";
    private const string Purpose = "field";

    public string Encrypt(string plaintext, string contextAad)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(contextAad);

        var dek = RandomNumberGenerator.GetBytes(32);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[16];
        var aad = CreateAad(contextAad);
        try
        {
            using (var aes = new AesGcm(dek, 16))
            {
                aes.Encrypt(nonce, plaintextBytes, ciphertext, tag, aad);
            }

            var wrappedDek = kekProvider.WrapDek(dek);
            return string.Join('.',
                FormatVersion,
                kekProvider.KeyId,
                Encode(wrappedDek),
                Encode(nonce),
                Encode(tag),
                Encode(ciphertext));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
            CryptographicOperations.ZeroMemory(plaintextBytes);
            CryptographicOperations.ZeroMemory(aad);
        }
    }

    public string Decrypt(string protectedValue, string contextAad)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedValue);
        ArgumentNullException.ThrowIfNull(contextAad);

        try
        {
            var parts = protectedValue.Split('.');
            if (parts.Length != 6 || parts[0] != FormatVersion || parts[1] != kekProvider.KeyId)
            {
                throw new CryptographicException("Unsupported protected-value format or key identifier.");
            }

            var wrappedDek = Decode(parts[2]);
            var nonce = Decode(parts[3]);
            var tag = Decode(parts[4]);
            var ciphertext = Decode(parts[5]);
            if (nonce.Length != 12 || tag.Length != 16)
            {
                throw new CryptographicException("Invalid protected-value cryptographic parameters.");
            }

            var dek = kekProvider.UnwrapDek(wrappedDek);
            var plaintext = new byte[ciphertext.Length];
            var aad = CreateAad(contextAad);
            try
            {
                using var aes = new AesGcm(dek, 16);
                aes.Decrypt(nonce, ciphertext, tag, plaintext, aad);
                return Encoding.UTF8.GetString(plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dek);
                CryptographicOperations.ZeroMemory(plaintext);
                CryptographicOperations.ZeroMemory(aad);
            }
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            throw new CryptographicException("Invalid protected-value encoding.", exception);
        }
    }

    private static byte[] CreateAad(string contextAad)
    {
        return Encoding.UTF8.GetBytes($"{Purpose}|{contextAad}|{FormatVersion}");
    }

    private static string Encode(byte[] value)
    {
        return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] Decode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return Convert.FromBase64String(base64);
    }
}
