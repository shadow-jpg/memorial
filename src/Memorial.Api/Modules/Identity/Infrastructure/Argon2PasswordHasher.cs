using System.Security.Cryptography;
using System.Text;
using Isopoh.Cryptography.Argon2;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;

namespace Memorial.Api.Modules.Identity.Infrastructure;

public sealed class Argon2PasswordHasher : IPasswordHasher<ApplicationUser>
{
    private const int MemoryCost = 19456;
    private const int TimeCost = 2;
    private const int Parallelism = 1;
    private const int SaltLength = 16;
    private const int HashLength = 32;

    public string HashPassword(ApplicationUser user, string password)
    {
        var config = CreateConfig(password);
        config.Salt = RandomNumberGenerator.GetBytes(SaltLength);
        try
        {
            using var argon2 = new Argon2(config);
            using var hash = argon2.Hash();
            return config.EncodeString(hash.Buffer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(config.Password);
        }
    }

    public PasswordVerificationResult VerifyHashedPassword(
        ApplicationUser user,
        string hashedPassword,
        string providedPassword)
    {
        try
        {
            if (!Argon2.Verify(hashedPassword, providedPassword, Parallelism))
            {
                return PasswordVerificationResult.Failed;
            }

            return NeedsRehash(hashedPassword)
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Success;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    private static bool NeedsRehash(string hashedPassword)
    {
        var config = new Argon2Config();
        try
        {
            if (!config.DecodeString(hashedPassword, out var expectedHash) || expectedHash is null)
            {
                return true;
            }

            using (expectedHash)
            {
                return config.Type != Argon2Type.HybridAddressing ||
                       config.Version != Argon2Version.Nineteen ||
                       config.MemoryCost != MemoryCost ||
                       config.TimeCost != TimeCost ||
                       config.Lanes != Parallelism ||
                       config.Salt?.Length != SaltLength ||
                       expectedHash.Buffer.Length != HashLength;
            }
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            return true;
        }
    }

    private static Argon2Config CreateConfig(string password)
    {
        return new Argon2Config
        {
            Type = Argon2Type.HybridAddressing,
            Version = Argon2Version.Nineteen,
            MemoryCost = MemoryCost,
            TimeCost = TimeCost,
            Lanes = Parallelism,
            Threads = Parallelism,
            HashLength = HashLength,
            Password = Encoding.UTF8.GetBytes(password)
        };
    }
}
