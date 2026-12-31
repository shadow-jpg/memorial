using System.Net;
using System.Security.Cryptography;
using Memorial.Api.Shared.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class FieldEncryptionTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    private static readonly string TestKek = Convert.ToBase64String(Enumerable.Range(0, 32).Select(value => (byte)value).ToArray());

    [Fact]
    public void RussianTextRoundTripsThroughAesGcmEnvelope()
    {
        var encryptionFactory = factory;
        var encryption = encryptionFactory.Services.GetRequiredService<IFieldEncryptionService>();
        const string plaintext = "Память, частные сведения и текст: привет, мир!";

        var protectedValue = encryption.Encrypt(plaintext, "copyright:user-123:contact");
        var decrypted = encryption.Decrypt(protectedValue, "copyright:user-123:contact");

        Assert.Equal(plaintext, decrypted);
        Assert.DoesNotContain(plaintext, protectedValue, StringComparison.Ordinal);
    }

    [Fact]
    public void EncryptingSamePlaintextTwiceUsesDifferentDeksAndNonces()
    {
        var encryptionFactory = factory;
        var encryption = encryptionFactory.Services.GetRequiredService<IFieldEncryptionService>();

        var first = encryption.Encrypt("same private value", "test:object");
        var second = encryption.Encrypt("same private value", "test:object");

        Assert.NotEqual(first, second);
        Assert.Equal("same private value", encryption.Decrypt(first, "test:object"));
        Assert.Equal("same private value", encryption.Decrypt(second, "test:object"));
    }

    [Fact]
    public void ProtectedValueContainsVersionKeyIdWrappedDekNonceTagAndCiphertext()
    {
        var encryptionFactory = factory;
        var encryption = encryptionFactory.Services.GetRequiredService<IFieldEncryptionService>();

        var parts = encryption.Encrypt("private", "test:metadata").Split('.');

        Assert.Equal(6, parts.Length);
        Assert.Equal("v1", parts[0]);
        Assert.Equal("local-v1", parts[1]);
        Assert.All(parts.Skip(2), part => Assert.False(string.IsNullOrWhiteSpace(part)));
    }

    [Fact]
    public void CiphertextTamperingThrowsCryptographicException()
    {
        var encryptionFactory = factory;
        var encryption = encryptionFactory.Services.GetRequiredService<IFieldEncryptionService>();
        var parts = encryption.Encrypt("private", "test:tamper").Split('.');
        var ciphertext = parts[5];
        parts[5] = (ciphertext[0] == 'A' ? 'B' : 'A') + ciphertext[1..];
        var tampered = string.Join('.', parts);

        Assert.ThrowsAny<CryptographicException>(() => encryption.Decrypt(tampered, "test:tamper"));
    }

    [Fact]
    public void WrongContextAadThrowsCryptographicException()
    {
        var encryptionFactory = factory;
        var encryption = encryptionFactory.Services.GetRequiredService<IFieldEncryptionService>();
        var protectedValue = encryption.Encrypt("private", "copyright:user-1");

        Assert.ThrowsAny<CryptographicException>(() => encryption.Decrypt(protectedValue, "copyright:user-2"));
    }

    [Fact]
    public async Task DifferentKekCannotDecryptProtectedValue()
    {
        var firstFactory = factory;
        await using var isolated = await CreateIsolatedFactory();
        using var secondFactory = isolated.WithWebHostBuilder(builder => builder.UseSetting(
            "Crypto:LocalKekBase64",
            Convert.ToBase64String(Enumerable.Repeat((byte)255, 32).ToArray())));
        var first = firstFactory.Services.GetRequiredService<IFieldEncryptionService>();
        var second = secondFactory.Services.GetRequiredService<IFieldEncryptionService>();
        var protectedValue = first.Encrypt("private", "test:keys");

        Assert.ThrowsAny<CryptographicException>(() => second.Decrypt(protectedValue, "test:keys"));
    }

    [Fact]
    public async Task InvalidConfiguredKekLengthFailsClearlyOnFirstUse()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var invalidFactory = isolated.WithWebHostBuilder(builder =>
            builder.UseSetting("Crypto:LocalKekBase64", Convert.ToBase64String(new byte[31])));
        var encryption = invalidFactory.Services.GetRequiredService<IFieldEncryptionService>();

        var exception = Assert.Throws<InvalidOperationException>(() => encryption.Encrypt("private", "test:key-length"));
        Assert.Contains("32 bytes", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionWithoutKekStartsButEncryptionFailsLazilyAndDevEndpointsAreAbsent()
    {
        await using var isolated = await CreateIsolatedFactory();
        using var productionFactory = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Crypto:LocalKekBase64", string.Empty);
        });
        using var client = productionFactory.CreateClient();

        using var health = await client.GetAsync("/health/live");
        using var dev = await client.GetAsync("/api/v1/dev/captured-emails?to=x%40example.test");
        var encryption = productionFactory.Services.GetRequiredService<IFieldEncryptionService>();
        var exception = Assert.Throws<InvalidOperationException>(() => encryption.Encrypt("private", "test:production"));

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, dev.StatusCode);
        Assert.Contains("Production", exception.Message, StringComparison.Ordinal);
    }

    private static async Task<MemorialApiFactory> CreateIsolatedFactory()
    {
        var isolated = new MemorialApiFactory();
        await isolated.InitializeAsync();
        return isolated;
    }
}
